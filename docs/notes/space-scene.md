# Space scene

Notes moved from `CLAUDE.md` (its index lists every notes file). Code comments citing `CLAUDE.md "<section>"` mean the section or bullet of that name here.

## Space scene

`Space.unity` holds only a camera, two directional lights, post-processing and `SpaceLevel`, which builds the current
orbit at startup from `Session.StationIndex` (new game: station 78 Var Hastra, ship 10 Phantom, `Status::resetGame`).
Research: `Reference/research/space_level_setup.md`, `space_backdrop.md` (+ `space_backdrop_sim.py`), `space_props.md`.

- **One level = one station orbit.** Station at the origin, the other stations of the system are planets. Visible
  jumpgate only in the system's `jumpgateStation` orbit.
- **Empty orbits** (`OrbitLayout.IsEmptyOrbit`, `Status::inEmptyOrbit` 0xb8ee8; no docking, no station target): 102-104,
  109, 110, 132-134 always, 111 (Luur) above index 0x5d, 101 (Herjaza, the Valkyrie's orbit) from 0x54 (the
  battlestation is in the Void then; remake: back once the player rebuilt it, shop.md "Valkyrie"), 78 at index 0 / 1 (the prologue, the rescue, a menu backdrop rolled there); the
  station's model stays in 27 / 110 / 111 (`Level::createSpace` 0xbc0f6, `OrbitLayout.stationObject`). Free play and
  sessions read index 20.
- **Stable layout:** the original's RNG is `java.util.Random` (`JavaRandom`), seeded per station: jumpgates and sky
  rotation `2 * station` (separate sequences), sun/planets `300 * station`, asteroid count/centre `station`.
  `OrbitLayout` reproduces the research tables exactly. Everything the original randomises per visit uses
  `UnityEngine.Random`.
- **Rotations:** game `setRotation(x, y, z)` = Rx*Ry*Rz; `OrbitLayout.RotationToUnity` mirrors it and undoes the
  import's 180 deg yaw, so game (0, pi, 0) (stations, gates) = identity and an undocking player faces Unity -Z.
- **Sky:** stars `systemIndex % 3` + nebula `system textureIndex`, rotated per station (`_SkyRotation`); it is
  `RenderSettings.skybox`, so it also gives ambient light (`SkyReflection.Update` = DynamicGI.UpdateEnvironment wherever
  the sky is set). The
  environment reflection is the system's reflection cubemap, as the original binds it (`MGame::OnInitialize` /
  `ModMainMenu::OnInitialize`: `TextureCreate(0x2efe + textureIndex)`, the alien orbit 0x2f08, `ChangeCubeTexture`):
  `Resources/GoF2Reflections/cubemap_skybox_000..018` (glossy convolution) as Unity's custom environment reflection
  (`SkyReflection.SetSystem`, from `OrbitBuilder.SetupSky` and `StationLevel`'s lighting; a mod system its template's). No
  realtime probe (both quality levels have them off). `GoF2/Hull` and `GoF2/EmissiveCube` sample it as the global
  `_GoF2ReflectionCube` (set with it, PR #106): `unity_SpecCube0` came out empty in the Android build (Forward on the
  Mobile renderer). **Hangar cubemaps** (remake, PR #110, a departure: the original never binds 0x2ef4..0x2ef7): while
  the hangar is shown its race's own (`SkyReflection.SetHangar(HangarIndex)`, `Resources/GoF2Reflections/cubemap_hangar_terran
  / vossk / nivelian / midorian`, glossy convolution; the Supernova systems too), the Valkyrie hangars (7 / 8) a black one
  (no reflection, the rim stays), a mod's own hangar and the lounge the system's.
  **Size** (2026-11-16): `HangarCubemapCapture` captures 256 px faces (a 256 x 1536 strip, was 512); phones import every
  cubemap of the folder at 128 px faces (`ImportPostprocessor.ReflectionCube`, Android / iPhone Max Size 128: a cubemap's
  Max Size limits the face, not the strip).
- **Skies** (remake, 2026-11-14; Options > Graphics "Skies", `Settings.SkyStyle`, Original by default: the others invent
  detail; the user: "4 options. chorus enhanced on its own which is only a slight improvement whereas es2 is es2 styled then
  chorus and es2 combined should be the best of both worlds"): **Original**; **Enhanced** (below: the upscaled layers and
  sharp stars, and Chorus's way with a painted sky: its brightest part again as a sharper image patch); **EVERSPACE 2
  style** (as ES2 builds a location, "Nebula clouds" below: the sky sphere only ES2's clustered three-layer star field and,
  under the fuller skies, a faint sky-wide nebula; each bright region a distant 3D local nebula, local ones round the orbit;
  no painted nebula); **Combined** (Enhanced, ES2's faint star field behind GoF2's stars, ES2's local nebulae round the
  orbit). A first pass drew ES2 style as tinted masks and a band on the sky (fog walls: the user asked whether ES2 really
  looks so; it doesn't, its nebulae are 3D clouds). `World.GoF2SkyLayers.Build` makes each a layered sky (mods-world.md "Layered skies") with
  `"base"` (the game's nebula under the layers, its stars over them: `SpaceSkyCore` `Sky()` draws BaseNebula, ChorusSky with
  its star mask last, then BaseStars) except ES2 style; the layers need "Live mod skies" (else Enhanced's layers and stars
  alone). The remake's own assets (`Reference/tools/sky/sky_layers.py`, `Resources/GoF2SkyLayers`, named "gof2:<name>" by any
  sky's layers, mods' too): `star_mask.png` (tileable 4096, three gaussian star layers: 1800 bright, 7000 middle, 32000 faint),
  `nebula_masks.png` (tileable 2048 x 1024, domain-warped spectral noise: billows, laned filaments, haze), `patch_0XX.png`
  (each sky's brightest region from GoF2SkyHd's nebula upscaled 4x again from its 1024 shrink, sampled into the patch's own
  projection, ChorusLayer's mapping inverted; 1536 px over at most 40 deg, feathered alpha) and `layered_skies.json` (per sky:
  up to four bright regions by peak-finding on a smoothed panorama, their size, colour and brightness; the band's normal, the
  bright directions' least spread axis, and how flat they lie; main colour, coverage; the patch's heading / elevation).
  `GoF2SkyLayers.Toward`: a layer centred on a cube-frame direction w: heading atan2(w.x, w.y), elevation asin(w.z) / (pi / 2).
  Tests `GoF2SkyLayersTests`.
  **A start that hangs** (#371, 2026-11-27: EVERSPACE 2 style crashed a Realme RMX3370, Adreno 6xx class, Android 13, and
  every start after hung at the loading screen, the option out of reach; on an S24 Ultra, Adreno 750, it draws fine at
  60 fps): `Settings.GuardStartup` (Bootstrap, players only) marks each start (`startupPending`) and the main menu clears
  the mark after 180 frames (`Settings.StartupReached`); a start that finds the mark still set, with Skies not Original
  or Nebula clouds on, puts Skies back to Original and Nebula clouds off and logs a warning. Test
  `NebulaCloudsTests.AStartThatNeverReachedTheMenuPutsTheSkiesBack`. The crash itself not reproduced (no Adreno 6xx here).
- **Enhanced skies' layers and stars** (remake, 2026-11-14, the user's request to rebuild GoF2's skies "the same way Chorus
  does"; "Skies" Enhanced and Combined, `Settings.EnhancedSkies`): `OrbitBuilder.Enhance`
  puts `Resources/GoF2SkyHd` on the game's own layers of a sky (not a mod's images, not a Chorus sky): its stars_00X /
  nebula_0XX cubemaps (the same 2048 faces) and their star lists drawn by `GoF2/SpaceSky` (`World.SkyStars`, `SpaceSkyCore`
  `StarPoints`). `Reference/tools/sky/enhance_skies.py` makes them from `GoF2Sky`: every point star of the stars layers
  (~23 - 44 thousand each) and every speck of the nebulae (a 5 x 5 peak standing 10 and 8x its neighbourhood's grain over
  its 9 x 9 median, its light falling off fast; up to a few thousand in the dusty ones, 015 / 016 / 018) goes into a list
  (direction, gaussian size, amplitude) and out of the image (its ring's median in its place; what stays: the big stars'
  halos, the clouds); each nebula face is then shrunk to 512 (the art's real detail), padded with 32 px of its neighbours
  (the faces meet without a seam), upscaled 4x by Real-ESRGAN's anime model (`realesrgan-x4plus-anime`; the user picked
  it over `realesrgan-x4plus`, which came out waxy), trimmed and brought back to the original's colours at low frequency.
  The specks had to come out first: a 512 shrink averages a 1 - 2 px speck away. The stars are drawn as gaussians 0.6 of
  their source size down to 0.6 of a screen pixel, brighter by the area lost, at most 2x; found through a 512 x 512
  grid a cube face (two slots a cell, the brightest first; one within half a cell of a face's edge also in the edge cell
  beyond; a pixel reads its 2 x 2 cells), built at load per pair of layers (4 kept). Chorus's own sky is up to four placed
  image patches; GoF2's nebulae don't fit that (even the patchy ones cover 15 - 60 % of every face), so they stay cube
  faces. The crossfade between systems (`InterstellarField.LoadBlendSky`, `_BlendStarGrid`) and the Khador rift (its
  material copies the sky's) draw the other sky's stars too. Needs 32-bit float textures (`SkyStars.Supported`), else
  the original skies. Tests `SkyStarsTests`.
- **Nebula clouds** (remake, 2026-11-14, the user: EVERSPACE 2's sky methods in the base game, "this shouldnt require es2s
  files", then "a closer approximation" from ES2's decomp and shader dump): `World.NebulaClouds` (spawned by `SpaceLevel`
  after the sky layers, not between the systems), drawn by `GoF2/NebulaCloud` (its header: M_Nebula_Local_Parent's formula
  and defaults). How ES2 builds a location (read from its files): its sky level (Map_Skybox_S0XX) holds only the stars sphere
  (M_Skybox_Stars: Brightness 10, noise Param 2), a matte and in some sectors a sky-wide nebula (BP_Skybox_Nebula_Global,
  Intensity 0.2); `BP_EnvironmentGenerator.ProcessSpaceObjects` makes each nebula of the sector's map a
  `BP_Skybox_Nebula_Local` at its direction and distance (x SpaceObjectDistanceScale 2000) with its Radius, Seed, Color,
  UseSystemColor and Density, plus a volumetric fog field inside one ((1 - d / r)^0.5 x 0.05); a local nebula's construction
  script makes of 101 random points in its sphere those under HalfHeight 0.3 x radius x r^2 off its plane each a flat piece
  (SM_Skybox_Nebula_Local: a 5 km plane) at a random turn, scaled 1-3 x radius / 10 km, with random values and a mask channel.
  Here: near clouds (`NearClouds`: the option, or the styles ES2 style / Combined) 0-3 by the orbit's nebula sky's coverage,
  6-14 km (the far plane is 15 km) a few km out, seeded by the station; and in ES2 style (`RegionClouds`) each of the sky's
  bright regions (GoF2SkyLayers' layout) a distant cloud in its direction (the sky's turn), 45 km out, as wide on the sky as
  the region, its own colour; the material's system colour the sky's main colour. Pieces 0.25-0.75 x radius half-wide
  (ES2's). Light (2026-11-15, "fix the gaps"): ES2 lights its crushed opacity (a piece's mean 2.4e-4 with the remake's
  masks, 3.7e-4 with ES2's, measured) by Brightness 10000 under its auto exposure; here each cloud's light (its vertex
  colour, float) is set so its mean over its disc is its target, the region's own brightness (near clouds half the sky's),
  counting its pieces' overlap and their seen share at a random turn after the edge-on fade (0.268): ES2's exposure, per
  cloud. Colours: the regions' / the sky's main colours saturated 1.6x (GoF2's are pale averages, ES2's nebula colours
  vivid; 1.3x: 1.6 drifted mixed regions' hue). Colours (second pass): each region's two main hues (`sky_layers.py`
  `two_hues`: k-means by chromaticity, weighted by light; `colorA` / `colorB`): a distant cloud the heavier, its thin edges
  the other (per vertex, uv3; the average of 007's brown and teal region was a beige that saturated to yellow); a near cloud
  one of the regions' hues, its edges the sky's main colour (the material's `_SysColor`, ES2's system colour). Pieces dim
  from half the cloud's radius out (smoothstep), so a cloud fades out instead of ending at an edge. A piece fades within its
  own size of the camera (km-wide pieces filled the view as discs). ES2's fog inside a
  nebula: where the first near cloud's middle lies within its radius and the system has no fog of its own, the scene's fog
  in its colour, linear, fully hazed at 3 x its radius / (1 - d / r)^0.5 (6-40 km). The remake's own masks
  (`Reference/tools/sky/nebula_clouds.py`: tileable spectral noise, no detail under 12 px, smoothed, each channel's values
  mapped onto ES2's masks' distribution (their 5 % quantiles, numbers only: ES2's crushing curve shows only a mask's top,
  where ES2's have broad plateaus; a wider distribution showed as crumbly specks), before that each channel's mean
  brought to ES2's masks' ~0.5, which its crushing opacity needs) and `nebula_clouds.json` (each sky's coverage, brightness
  and three main colours); a mod's `textures/cloud_masks.png` replaces them (`ModTextures.SkyLayer`: the ES2 mod gives ES2's
  T_Skybox_Nebula_001 / 002 / 005). Compared in Unity renders, nebulae 005 / 007 / 008 / 016: with ES2's masks they read as
  ES2's do; the remake's come close. Tests `NebulaCloudsTests`.
- **SRP Batcher** (2026-10-22): every shader the scenes draw is compatible, `GoF2/SpaceSky` too (its per-material values in
  `UnityPerMaterial`). A renderer with a MaterialPropertyBlock falls out of it: `PartAnimation.ownMaterials` (GunRig: the
  projectiles, muzzle flashes, impacts) writes their fades into a copy of the part's material made once instead (a fleet
  battle: SetPass calls 244 -> 114); the rest (stations, rooms, sky layers, explosions, pooled by material) keep the block.
  `HullWarpIn` and `HullHitFlash` drop theirs (`SetPropertyBlock(null)`) when the effect ends, where the renderer had none
  before (they note `HasPropertyBlock()` on finding it); one that had a block keeps it, values and all (Unity can't take
  single values out of a block).
- **Fog near-plane fade** (2026-12-01, Discord "Space particle upgrades"): the dust sprites face the view plane, as the
  original's (`SpriteSystemDraw` spreads the corners along the camera's right / up), so the near plane cuts one whole.
  The original fades by distance only, so a 500 m fog sprite passing beside the camera was still near full strength and
  popped out. The remake also fades SET_FOG by depth ahead of the camera over 50 m (`_NearFade`, `SpawnDust`); the
  stars keep none (2 m sprites, already gone within 100 m). Camera-facing sprites were asked for and not done: not the
  original's look.
- **Phones' fill rate and lights** (2026-11-30): the flight scene's costs a phone feels, cut on the low settings only.
  - **Fog sprites at Low**: SET_FOG's 15 additive sprites of 10 000 units (500 m, `OrbitBuilder.SpawnDust`, `SpaceDust`)
    wrap round the camera at full strength from 50 m in, so 2-5 of them cover the whole screen at any time. At detail
    distance Low (`Settings.DetailDistance` 0: the Low preset, Android's default)
    the orbit gets 6 of 6000 units: thinner haze, about a third of the overdraw. From the next orbit; the Fog option (the
    scene's linear fog, off from Medium down) doesn't touch them, so Medium keeps the original's 15.
  - **Cloak copy** (`CloakPass`): the frame's copy runs only while a requested cloak is on screen: `Request(owner, on,
    shownBy)` takes the renderers to ask (`Renderer.isVisible`, last frame's culling); `NpcCloak` passes its hull's, the
    player's cloak, shield bubble and blaze haze pass none (always). A cloaked NPC's lights (CloakGlow, drawn only by the
    pass) go with its hull off screen. On phones (`Application.isMobilePlatform`) the copy is half size, bilinear: the
    shaders read it by normalized screen UV and bend it by up to 100 px, so it doesn't show.
  - **Headlights' bounce light** only from detail distance High (EVERSPACE 2: VFX quality 3 and up); Low / Medium keep
    the spot alone, one per-pixel light and no ray a frame fewer.
  - **Shader costs**: `GoF2/Cloak`'s gamma-space sun uses URP Core's `FastLinearToSRGB` / `FastSRGBToLinear` on
    `SHADER_API_MOBILE` (the exact curve's pow per channel elsewhere). `GoF2/ShieldBubble`'s two energy bands (six noise
    reads) sit in a uniform branch on `_GoF2RemasteredFx`, no longer computed and multiplied by 0 with it off. The Enhanced
    skies' `StarPoints` compiles in only with the local keyword `_SKY_STARPOINTS` (`SkyStars.Keyword`: `SkyStars.Apply`
    sets / clears it, `KhadorFx` copies the sky's keywords to the rift, `InterstellarField.LoadBlendSky` sets it on the
    sky that blends another's stars in), and reads its data as `& 1023` / `>> 10` (`SkyStars.DataWidth` 1024, asserted in
    `SkyStarsTests`); `GoF2/SpaceSky` has no `multi_compile_instancing` (a skybox is never instanced; VR's stereo needs
    no pragma, as URP's `CoreBlit`). The hazard volumes' inside view (`GoF2/HazardVolume`, Cull Front / ZTest Always) ran
    its whole procedural shader over the sphere's screen area from outside, x 0: `HazardLooks.SetOverlay` enables its
    renderer only with `_Amount` >= 0.001 and `Camera.main` inside (the shader's own test, object radius 0.5, on the CPU).
    `GoF2/HazardCloud`'s per-pixel noise is left: baking it needs a new texture asset.
- **Fog in builds**: Graphics > Fog Modes is Custom (Linear / Exp / Exp2 kept, `m_FogStripping: 1`, PR #106): on Automatic
  the fog variants were stripped, since no scene has fog on (the game turns it on from code).
- **Unity7 lighting calibration** (7000.0a23, URP17.7): the engine divides its BRDF by PI and migrates default
  exposure to `-log2(PI)`. `HullForwardPass` divides only the older manual cube/rim, GoF3 lighting, authored emission
  and radial-fog colour by PI. The gamma-sun path first recovers the legacy diffuse before its nonlinear conversion.
  Standard URP lighting keeps its own normalization. This prevents a0.2 legacy reflection becoming0.628 at default
  exposure. Unlit backgrounds, panels, travel effects and Cloak keep their authored/copy colours; adding the BRDF
  exposure multiplier there would brighten them again. `LegacyLightingCalibrationTests` checks actual GPU pixels
  against the previous formula and standard Lit/Unlit controls, including gamma lighting, fog and mod emission.
- **Hull reflection** (`GoF2/Hull` = `Assets/Shaders/Hull.shader`, a copy of URP 17.7's Lit.shader with one change:
  ForwardLit's fragment is `HullForwardPass.hlsl`'s, URP's own plus the original's `BumpRimCubeShader` terms from the
  fragment source in libgof2hdaa.so: + cubemap(reflect) x clamp(smoothstep(0.6, 1, 1 - N.V), spec^2, 2 spec + rim) +
  rim x spec^2 x rimColor, spec = the specular map, `_MetallicGlossMap`'s alpha; sampled with the GPU's mip choice; x (1 -
  metallic)): the ships, stations, turrets and objects with a specular map (165 materials, `AssetImport`), not the hangar /
  bar rooms or the sky props (plain URP Lit, the original's have no cube reflection); globals `_GoF2HullReflection` (1) and
  `_GoF2HullRimColor` (3 x `DAT_00258d34[sysTex]`, the sun colour table but systems 11 / 15, `StarSystem::initLight`).
  URP Lit alone reflected ~4 % (a dielectric): the hulls had none of the original's shine. The mods' material templates
  (`ModAssetsBuilder`) use it with `_GOF2_PBR`, which leaves the GoF2 terms out (2026-10-17, the user's report: mod ships
  milky white in the hangars): a mod's `_MetallicGlossMap` alpha is PBR smoothness over the whole hull, not the original's
  sparse specular mask (the game's 39 ship maps: mean 0.21, mostly 0; GoF3's hulls 0.3-0.6 everywhere), so the terms laid
  the bright hangar cubemap over every panel on top of URP's own reflection. In a GoF2 hangar (`SkyReflection.SetHangar`;
  `SetSystem` clears both for space and the lounge) the mods' PBR hulls also lose 70 % of their indirect light
  (`_GoF2PbrIndirectDim`, through URP's occlusion: they have no occlusion map) and take their main light from above, the
  camera's left and toward it instead of the key light's camera side (`_GoF2PbrLight` / `_GoF2PbrLightColor`:
  `HullForwardPass` takes the main light's term out and puts that one in; `SkyReflection.HangarPbrLightToward` /
  `HangarPbrLightStrength`): front-lit the PBR hulls had no shading, the original's textures carry theirs painted in.
  Matched by eye to GoF3's own render of the Cronus (thumbs/ship_terran_020); the room and the game's ships are unchanged.
  `ModAssetsGuard` puts the keyword back before a build (else the variant is stripped). A mod's hangar / bar goes back to
  Lit (`ModMaterials.PlainLit`; it enables the material's keywords again after the shader switch, which dropped
  `_EMISSION`, so every mod room lost its glow until 2026-10-24). A player build keeps only the variants its materials
  use, and none of the game's own is URP Lit with emission outside a transparent one: `Resources/GoF2Mods/RoomVariants`
  (`ModMaterials.RoomVariants`) holds each mod template as `PlainLit` makes it (URP Lit, `_GOF2_PBR` left out), else
  the rooms glowed only in the Editor, which compiles a missing variant on demand (the GoF3 Manticore's hangar, its
  lighting baked into its emission, a flat grey in the releases until 2026-11-21). A glowing mod material carries
  `RealtimeDirectEmission` (`ModMaterials.Glowing`; it had `None`, and the 2026.11.20 release drew every mod object but
  the kit ships without its emission). Tests `ModHullLightingTests`. Measured: no frame-time
  difference (a 4K frame filled with hull, on, off and plain Lit within ±0.1 ms). When URP is updated, copy its Lit.shader
  again and redo the two marked lines. Anything that picks hull renderers by shader name accepts "GoF2/Hull" (the cloaks,
  the star map). Its materials keep the MotionVectors pass on (2026-10-28): URP's LitShader editor, which the shader
  borrows, doesn't know "GoF2/Hull" and turns the pass on whenever the Editor loads one; `AssetImport` turned it off, so
  every Play mode session, batch run and build rewrote ~170 .mat files.
  **The mods' features in the mods' variant alone** (2026-11-14, the user's "what can we do to improve performance for
  ios"): EVERSPACE 2's structure layers and rim, Chorus's layers, tissue, crystal, shell and far kicker, the glow wave,
  the lava and the hit flash are compiled into ForwardLit only under `_GOF2_PBR` (`#if defined(_GOF2_PBR)` round their
  calls in `HullPassFragment`): every mod material is a `ModMaterials` copy of a ModAssets template, all of which carry
  it, and the game's hulls never do, so the game's ships, stations and asteroids draw without that code (a mobile GPU
  sizes a shader's registers for its heaviest path, its branches taken or not). No new keyword and no new variant (a
  `shader_feature` set only on runtime materials would be stripped from builds). Tests `ModHullLightingTests.
  TheGameHullsVariantLeavesTheModFeaturesOut` (both variants compile), `ChorusLayersTests` (the Chorus, wave and lava
  materials carry `_GOF2_PBR`). Its gain is unmeasured: that needs a device.
  **No discard in the game's hulls** (2026-11-30, phones: a `clip` anywhere in a shader costs tile GPUs their early depth
  test, Apple's HSR, Mali's FPK, Adreno's LRZ, branch taken or not): the wreck burn and cut (`HullWreck.hlsl`) are in the
  new `_GOF2_WRECK` variant alone (`multi_compile_local_fragment` in ForwardLit, DepthOnly and DepthNormals: it is only
  set on runtime copies, `WreckBreakup.WreckVariant`, one per material, shared, used by the wreck pieces and the warp-in,
  which puts the ship's own materials back once whole); decals and liveries under `_GOF2_PBR` (only kits have them, kit
  parts are mod materials), a missing decal no longer `clip(-1)` but the copy's passes off (`ModShips.ApplyDecals`,
  `SetShaderPassEnabled`); Chorus's shell push and dissolve (`ChorusIsShell`) compiled out without `_GOF2_PBR`, which
  ForwardLit now declares for both stages and the ShadowCaster / DepthOnly / DepthNormals passes declare too (the game's
  hulls' vertex shaders read no noise). `_GOF2_WRECK` doubles the forward and depth variants a build compiles (Hull ~290,
  "Build times" in platforms.md). The sun's gamma path converts with URP Core's `FastLinearToSRGB` / `FastSRGBToLinear` under
  `SHADER_API_MOBILE` (9 pow a pixel to 3; exact on PC). Environment reflections stay on (turning them off changes the
  look). Unmeasured on a device.
- **Sun/planets:** quads 1000 m from the camera, drawn at the far plane (`GoF2/Backdrop`; with the sky layers drawn by
  `BackdropPass` right after the skybox, LightMode `GoF2Backdrop`, so they are in the opaque texture the cloak and the shield
  bubble refract: in URP's transparent pass the cloak showed black over a planet); the sun at the texture's own
  brightness (additive, like the original), only its near-white core lifted into HDR (×1.6, `_CoreGlow`) under the
  remake's bloom; sun swells + streak near the screen centre (the supernova system, system 27 before 0x9e: the sun keeps
  game +x as its up and its size (also at Tadram 113 / Naneroh 109, whose sun slot 6 lies 0.02 deg off game x: a float
  "parallel" test gave them the camera's up, so it rolled with the view; `Backdrop.SupernovaSunRotation`), and a
  sn_sun_011 glow of 0.3 × the sun + the swell rolls with the camera and makes the streak; `StarSystem::render` with
  +0xc). Modified (#187): the streak (lifted by `_CoreGlow` like the sun) adds over the sun's disc per channel at most
  what the sun leaves below white (`GoF2/Backdrop` `_SunInStreak`, applied before the lift: the original adds in gamma
  space into 8 bits, where the white middle saturates; in linear HDR a line brighter than the sun ran through it); in
  the supernova system only against the glow quad (the sun under it has its own texture and a world-fixed roll the
  uv mapping can't follow, so the streak can still pass its white there); no swell or streak in the station
  (`Backdrop.NoSwell`). Planets mirrored so their lit rim faces the sun. Mission 0 (the prologue and the main menu's
  backdrop after `Status::resetGame`) halves the orbit planet unless a texture size rule replaces it; no camera zoom
  on the orbit planet in the planet ring orbits and the alien orbit; the alien orbit has its sun straight ahead and
  `planet_void_big` at yaw 5.2347 (60 deg to the right), unseeded size; K'ontrr (system 20) swaps 58's and 62's planet
  textures like the original (textures by the stations' file order, roles by the system's list).
- **No URP shadows** in space or the hangar (`OrbitBuilder.SetupLights`' sunShadows, `StationLevel.ApplyHangarLighting`;
  the Space Lounge keeps its room's): within URP's 50 m shadow distance the player's hull shaded itself as a photo
  camera came close (a player's report, 2026-10-17); the original draws none, the hangar has `HangarShipShadow`.
- **Lights:** LIGHT0 toward the sun (`clamp(15 * sunColour, 0, 2)`), LIGHT1 from the orbit planet (Unity +Z), linear fog
  in 6 systems. Camera: vertical FOV 1.22 rad, near 1 m, far 15 km, chase offsets (0, 600, -1338) / (0, 600, -650) game
  units.
- **Main menu background** (`MenuBackground`, like the original: `ModMainMenu::OnInitialize` 0x1a46dc, CutScene(2),
  Level type 2): `Status::resetGame` (`Session.ResetNewGame`; not while the ending is pending) and a random main-game
  station 0..99 (`Galaxy::getStation(nextInt(100))`; the ending keeps its station) on every menu entry, its orbit built
  with `OrbitBuilder` like a flight level, with the ordinary free-flight traffic (`Traffic` / `TrafficPlan` / `NpcShip`
  on the empty mission: patrols in the box in front of the station, raiders fighting the locals, freighters 1-4 km
  beside it, the static Terran battleship, jumpers, respawns) and the station / gate volumes
  (`OrbitBuilder.AddObstacles`) the fighters turn away from; the player exists but inactive at the origin (an
  untargetable dead `Target`). Camera (`MenuCamera`, CutScene::process mode 2): fixed at (rnd(20000) − 20000, 0,
  rnd(60000) + 40000), yaw from −π/4 by dt·5e-5 (a turn every ~126 s), fov 0.92, near 200, far 200000; the station is
  only in view for part of each turn. Remake: LODs kept (full detail before 2026-11-30); the stations are 1-5 km across (Tornard 57 reaches
  3.4 km out in front), so a camera spot inside or against the hull backs straight out (along game +z) until it is clear
  by a third of the station's size, at least 800 m (for the nearest spots about half the stations; at most ~5 km out);
  no asteroid within 150 m of the camera, measured from its surface (the biggest reach 390 m from their centre, Void
  crystals 670 m; a centre test put the camera inside one); no capital ship (battleship, carrier, Vossk battleship, a
  fleet battle's) with the camera inside or within 60 m of its boxes: its point is rolled again
  (`TrafficPlan.MenuCamera`, `AtMenuCamera`; a placement put the menu camera inside the battleship's hull); no traffic
  music under the menu theme (`Traffic.MenuBackdrop`).
- **Docking / launch:** within 16000 units of the station (`PlayerEgo::collidesWithStation`), the HUD offers **Dock**
  (tap, F / Enter, or controller X). It only appears after the player has left that range once, because the undock spawn
  is inside it; the original requires the autopilot instead. Inside the range Dock beats a lock on the station or on a
  planet behind it (`FlightHud.DockBeforeLock`, #24: the action after the Dock prompt showed was a planet jump when that
  lock completed meanwhile, which looked like a launch). Docking loads `Station` straight away with no animation, like
  `MGame::dockEvent`. Launching from the station sets `Session.LaunchedFromStation`: a fixed camera 9000 units ahead
  watches the ship fly past for 7 s (`LevelScript`), then the chase camera eases in. The player has no control meanwhile
  (`ShipController.inputLocked`, weapons blocked); any key, button, stick, click or tap except Esc / Menu and the flight
  menus' keys (Q / E / V / K, View, D-pad left) skips it (`LevelScript::skipSequence`: the fly-in ends like its natural
  end, the chase camera eases in; with the launch camera option off it snaps); the menu keys do nothing until the fly-in
  ends (players' report: the menu opened under the hidden HUD and its pause looked like a frozen game). Same for the
  arrival fly-in. Meanwhile the HUD, the radar and its ship markers are hidden, only the orbit information shows
  (`MGame::OnRender2D` skips `Hud::draw` / `Radar::draw` while the fly-in holds LevelScript's cutscene flag;
  `.hud-launch`).
- The HUD has one action prompt (tap, F / Enter, controller X): Autopilot / Jump / Autopilot off (see "Navigation"),
  Mine / Abort / Stop mining (see "Mining"), else Dock.
- Music: the system race's space track, battle tracks by the number of hostile ships (see "NPCs and combat").
- **Lens flare** (`LensFlareView` in the flight HUD, under the HUD; `StarSystem::render2D` / `LensFlare::render2D`): 7
  images of `gof2_interface.png` (1288-1290 → `GoF2Hud/flare_0..2`) on the line centre → sun at t 0.5 / 0.25 / 0.75 /
  0.125 / 1/11 / -0.75 / -0.2, alpha 70 + I (40 + I), plus a full-screen glare of alpha I, tinted by the system's flare
  colour; I = 64 (80 Ginoya) · (1 − d / (H/2)) (`Backdrop.FlareIntensity`, also the sun swelling); shown while the sun
  projects in front within −W..2W / −H..2H, no occlusion. Sizes assume a 768-high canvas (64 px images). The alphas are
  raised to 2.2 (`GammaAlpha`): the original blends in gamma space, the linear-space UI turned the glare's 25 % white
  into a 54 % grey.
- **Extra sky layers** (`SkyLayers`, `GoF2/SkyLayer` far-plane shader, assets in `Resources/GoF2Backdrop/SkyLayerAssets`
  from **GoF2 > Build > Sky Layers**): camera-centred, world-aligned meshes in the original's order: planet ring sky
  (stations 120 / 126 / 130 / 132, before the sun and planets), supernova flares (system 27, mission ≠ 89 and < 158,
  turned by the nebula's sun-aligned R_sky so the fire streams out of the supernova, the nasty texture from 106, ×1.5
  speed above 106), storms (mission ≥ 90 in system 27 or nebula 16 / 18, a new random rotation each loop), asteroid belt
  (systems 24-26, lit by LIGHT0, clamped to LDR). The storm / flare parts use `PartAnimation.applyMaterialChannels`:
  `extra` = opacity (`_Fade`), `v5_0` = UV scroll (`_UVOffset`, 100 = one texture width, assumed). Modified (the user's
  picks): the flares fade from 100 to a steady 75 instead of the sidecars' 50 (`SkyLayers.FlaresFade` on a copy of the
  sidecar before `PartAnimation` reads it; the converter's `.gof2mesh.json` stays as written), and their low-poly UV
  sphere (12 rings x 24 segments) is subdivided onto the sphere at load (`SkySphereSmoothing`, 3 levels, midpoints
  shared per edge; u and colour on a spline through the rings' values, v from the angle around, the seam kept): no
  facets, and the scroll's speed changes smoothly between rings instead of jumping at every row. Its meshes need
  Read/Write (`AssetImport`). Tests `SkySphereSmoothingTests`.
- **Wormhole** (`Wormhole`, landmark 3, `PlayerWormHole::update` / `PlayerEgo::calcCollision`, decoded this time, not in
  the research files): exists until the game is won; visible when coming out of the Void, at the station the Void attack
  (`Session.VoidInvasionStation`) or in the alien orbit, index < 43; random spot (rand(80000) − 40000, rand(40000) −
  20000, rand(40000) + 40000), radius 40000, turned to the camera (+0.5 on the direction's x, a slight tilt); its two
  layers spin clockwise about the facing axis (a turn per 20 s / 10 s; the old rotation map turned it backwards). Timer:
  grows 3 s, open 60 s, shrinks 3 s, then gone or (alien orbit / attacked station) reopens elsewhere (alien orbit x
  ±(30000..90000), y 20000..60000, z −60000..−100000; else ±(20000..60000) per axis; index 29 / 41: that × 2.7 from the
  player); the mission lock keeps it open at index 40 (not alien) and 42 (alien). Pull (`PlayerCollision`): visible, not
  shrinking, within 40000: loop sound 34, the ship moves toward it by (40000 − d) / 256 units per 30 fps frame, camera
  hit; within 1000 = inside. The ride (`SpaceLevel`, `MGame::OnUpdate`): an active campaign mission advances first
  (index < 41, not 29 / 40; 40 only after Errkt's freighter went through, its hull carried into 41), entering early at
  29 / 40 / 41 kills the player (remake: during a level's cutscene then, the wormhole neither pulls nor takes the
  player, `SpaceLevel.WormholeHeld`; at 40 until Errkt's freighter is through it doesn't pull at all, `WormholeNoPull`:
  Errkt's call comes 40 s in wherever the player is, the cutscene following him drew a player near the wormhole in, and
  its pull near the centre outruns any ship; flying in still kills), 42 in the alien orbit is the level script's; then
  into the alien orbit (this station remembered as `Session.VoidReturnStation`, Status+0x84) or back out to it, arrival
  as a stream-out with the wormhole 10000 behind the player closing after a second (`LevelScript` ctor 0x16056c). HUD:
  545 "Wormhole" near the centre, icon 0x450 (`GoF2Hud/wormhole_icon`) elsewhere, never locked.
- **Spherical wormhole** (remake, the user's request, 2026-12-18; Options > Cosmetics "Wormhole": Original / Remastered,
  seamless, `Settings.SeamlessWormhole`, on by default): the wormhole drawn as a ball of bent space by effects only, with
  none of the original's model or textures, and flown through into the next orbit with no load. The rules above (place,
  timer, pull, who may ride, what the story does) are the original's in both; a change of the option shows at once.
  - The look (`WormholeView`, `GoF2PostFx/Wormhole.shader`): the wormhole of the film Interstellar. The user,
    2026-12-18, three times: of a first look with a ring of swirling arms round a clear window onto the other side, "a
    dark ball with light round it", "not the other side seen at once", "that film's is the real one, its passage too";
    of a second, a dark ball with a white hoop and the far station dim in its middle, with stills of the film's ball and
    passage: what is over there is bent in it, "it can't be that the station over there is plain to see with no bending
    at all"; and of that second look's passage, walls of bright streaks: "not up to standard". The light's way through
    it is worked out, not painted (`WormholeOptics`): the film makers' own space, the three-parameter "Dneg" metric of
    James, von Tunzelmann, Franklin and Thorne, "Visualizing Interstellar's Wormhole" (arXiv:1502.03809, eq. 5), with
    the film's numbers: throat 0.01 mouth radii long, lensing width 0.05 (`ThroatSeen`, `LensingWidth`). A 256 x 1 table
    of end angles (and how fast they change) for where the camera is, made again only once the camera has moved 0.2 % of
    its way. What that gives is the paper's picture: all of what lies through the hole in the ball, as a mirrored ball
    would show it (its middle what lies straight on, its rim what lies behind the far mouth), a sharp edge, and this
    side's stars and planets pushed aside only next to it (8 degrees at 1.3 radii, 3 at 2). What was in the ball at
    first was the other side: all of it, then its sky and no more (the middle of the ball is where the picture is bent
    least, so a station there stood plain, and a sun on the way flown, the Void's, is a ring in every further image of
    its sky). The user, 2026-12-18, with a still of that ball (the Void's violet clouds in it, in a grey region), after
    "the wormhole doesn't show the other region's colours directly" of the passage: "this wormhole, before one goes in,
    takes the current region's background directly, not the other side's", and its view "has to be moving as well, then
    once in the wormhole the player will feel it joins on with no seam". So the ball shows the passage itself as it is
    before a ride (below): a tube whose walls are this region's own sky (`WormholeView.Sky`, a cube map of its sky
    alone; the shader's `Tubed`), running at the pace a ride begins with (`WormholeTimeline.RestRate`, half a radius a
    second), seen through the ball: where the light through the ball ends is where a ray lies in the tube. The dark the
    tube is lost in is the ball's middle, its walls come out of that and go by toward the rim, and the rim is the dark
    behind. Nothing of the other end shows in it (the option's help no longer says the ball "shows the place it leads
    to"). A sky in the ball and in the passage is shown as the film's stills have it, black with stars and the bright
    hearts of its clouds (the shader's `Deep`: light `Knee` times that sky's mean is half gone, and a bright sky such as
    the Void's is no brighter in it than a dim one, `Exposure`), and its stars are put back as points (`Stars`: a
    picture of a sky pressed together five or ten times has none left; a star is in the pixels whose piece of sky it
    lies in, so it stays a point where the picture is pressed and is drawn out where it is stretched). Its stars are 0.7
    pixels wide while the ball is small in the distance and the passage's own 1.5 as it fills the view (`StarFine`,
    `StarWide`). Painted on it are only a faint line at the rim, a pixel or two wide and lit by what is bright in this
    region where it went round (`RimLight`), and a breath of it on the limb. The level's fog sprites (SET_FOG: 500 m
    wide, facing the view plane) thin out from 4.5 mouth radii to none at 2 (`WormholeView.Dust`, `SpaceDust.Thin`, a
    second say beside the jumps' `Fade`): they laid a grey veil over the dark ball, cut off in a disc where each met the
    ball's depth. This region bent round the ball comes from a cube map drawn ahead one side a frame (with its sun and
    planets), with the screen itself where the bent ray lands on it; the passage's two skies from two more, each a sky
    alone, this region's first (the ball shows nothing until it has it), all three the same size (the sky left was at
    half the size while only the passage's walls showed it). Mouth radius 400 m, space bent out to 4.6 radii. What is
    nearer to the camera than 1.6 times its own ship (110 m at least) is never bent: with a fixed distance the hull
    vanished on the way out, only its engine glow left.
  - The passage (`WormholeTimeline.Passage`, the shader's `Tubed`, `Meet` and `Ahead`; drawn, not the light's way worked
    out): a tube of sky with no mouth at either end, swaying and in folds as it goes. Its walls are the two regions'
    skies themselves, bent round the way flown and running past, dark with their stars as points: the sky left at first,
    laid over little by little by the sky ahead. The ball shows that tube already, so going in is its picture opening
    out round the ship and nothing else; at the end the sky ahead as it is comes up the tube with the arrival in it,
    small in the tube's far end, and is drawn out less and less until it is the space flown in. Nothing is painted,
    nothing is faded in, and nothing is done to the ship.
    How it came to that: the user, 2026-12-18, of eight looks in turn. Of the same optics with the throat drawn out to 4
    radii (the paper's fig. 13: the far sky a ball ahead in shells of itself): "in the passage the space stops turning
    for no reason, and the turning isn't right either; handle it with a background that changes colour, like Star
    Citizen's wormhole", whose crossing "is the more sensible one, only very long". Of a tube of drifting cloud: "why is
    the tunnel blurred as if under a sheet of frosted acrylic?" Of a tube with a wall like a mirror of water, coloured
    from one sky's tint to the other's, a light at its end: "what I want is the inside to be the same as that starry sky
    seen from outside, this is no different from flying inside plastic film"; "the exit is still a white point of light,
    I want a gentle fading out at the end, not like crawling out of a pipe"; "the tunnel doesn't change colour, it
    slowly becomes the other starry sky's colour"; "in the end it feels like a dimension unfolding, not a pipe's way
    out", and going in the same. Then the user described a passage, with a drawing of a wormhole as two sheets of space
    joined by a throat: the whole universe wrapped round the player, who sees their own doubles come nearer from far
    away, the ship drawn out longer and longer and then shorter again, the skies' pictures "replaced little by little by
    laying one over the other, one fading in, one fading out", and all of it again in reverse on the way out. Built so
    (both skies folded in toward the middle of the ride and out again, the one laid over the other for 2.3 s, twelve
    doubles of the hull, the ship drawn out to 3.2 lengths), it got: "drop the step with the doubles; and the effect
    still feels a bit odd. Can you look up the authoritative theory papers on Interstellar's wormhole and how this
    effect is done well? All I am satisfied with now is the hole's outer look and the effect of entering it, nothing of
    what comes after." The paper (VI, a camera flown through its wormhole) has no tunnel in a wormhole as short as the
    film's: the trip "was quick and not terribly interesting, visually", the picture in the ball "appears to scale up
    from its center, growing in size until it fills the frame", and then "only the new galaxy can be seen, because we
    now are actually inside that new galaxy"; a tunnel only in a long throat ("like traveling through a long tunnel, too
    much like things seen in previous movies": ring within ring of the far sky, IV, the first of the looks); and the
    film's own shots of the inside are the renderer's pictures under "layers of interpretive effects animation", its
    artists' work. Built as the paper's trip (the sky flown into alone, opening out from its middle, 1.5 s in and 2.5 s
    out), with a still of it: "the thing is, Interstellar's wormhole does have that kind of tube. I simply didn't want a
    tube to go in by and a tube to come out of, which doesn't mean it isn't to look like a tube; coming out is a slow
    withdrawal from the distortion into normal space. And the wormhole doesn't show the other region's colours directly,
    or there could be no background of sky boxes changing gradually." So what the earlier looks taught was drawn too
    wide: a tube it is to be, only made of the skies (no wall of its own, no haze, no tint, no light at its end), with
    no rim where it begins and no hole where it ends. Built so behind a ball that still showed the other end's sky, at
    rest, and went over into the tube's walls from the picture's edge inward within a second, it got the two sentences
    quoted under the look above: the ball shows this region's sky, moving, and going in joins on with no seam. And of
    that look's end (the tube opening out into the sky ahead, each ray's place in the band going over to its place in
    that sky, and the arrival coming into sight in it within a second), with three stills: the arrival "isn't
    good-looking, although it's right": "there shouldn't be ripples on water" (rings, where a band of sky laid again and
    again along the tube went over into a sky that lies once), "the station comes fading in, of all things: that is
    still less acceptable", and of a tube straight as a ruler "the tunnel needs some feel of folds and waves, for a
    passage can't be a straight line".
    The tube (`Tubed`): a ray `depth` radii down the wall (`Meet`; in a straight tube the cotangent of its angle off the
    way flown: the wall beside the camera at a right angle to the way, the far wall toward the way) shows a band of the
    sky round the way, 35 to 145 degrees off it (`BandFrom`, `BandSpan`), once every 6 radii (`TubeLong`), and the walls
    run past: half a radius a second in the ball, and on a ride 9.7 radii more (`Look.run`, `RunRadii`: half a radius a
    second at its ends, 1.8 in the middle). So what a sky has beside the way is drawn out along the tube beside the
    camera and small down the tube, comes out of its far end and goes by, as a wall does (the film's tube: dark, with
    stars and the bright hearts of clouds drawn out along it). A place in the sky keeps its side of the way, so nothing
    turns (the first look's rings read as a space that turns), and the band leaves out what lies along the way, which a
    tube draws round into arcs. The band is laid twice, half a length apart, the one fading where the other begins anew:
    no seam. Either way down the tube the wall is lost in the dark (`DarkFrom`, `DarkOver`; its stars go out little by
    little): there is no end to see, and no light. Stars are put back as points (`Stars`) and drawn out along the tube
    by what the walls run in 0.02 s (`Shutter`: the paper's fig. 12, the streaks in the film's ball "are a result of
    motion blur", its shutter "approximately 0.02 seconds"); the clouds by 0.3 of that (`CloudTrail`: with all of it the
    wall was a blur, not a sky).
    Its shape (`Line`, `Lean`, `Wide`): the tube's middle line sways off the way flown, up to two thirds of a radius to
    either side and up and down (`LineOff`), in waves 13 to 26 radii long, and its wall is drawn in and let out along it
    by a fifth or so (`WideBy`: two and three times round and all round, waves 6 to 10 radii long). Both lie in the tube
    as its walls do and run past with them, the camera on the middle line and looking along it: so the tube ahead sways
    as its bends come, its dark end is off the middle of the view and at times behind a bend, and the walls go by in
    folds. Long waves and no more than these, each standing where it is round the tube: short ones are the ripples
    again, and a wave that goes round is a tube that turns. Where a ray meets that wall is stepped to (`Meet`: eight
    steps, each the room left to the wall over how fast the ray comes nearer to it, no further than 2.5 radii; a bend
    the far tube is hidden behind is met where it hides it), and with none of the shape there the first step is the
    straight tube's place. The ball's tube is the same one, bends and all (`_Clear.y`), each wave a whole number of
    times in what the walls' run is counted in (`WormholeView.FlowWrap`, 600 radii).
    What the sway is laid by across the way (`WormholeView.TubeFrame`, the shader's `_Frame`) is level in the region
    the ride began in, and on the way out it is that same direction as the eye has it: made in the region left (`_Other`
    turns the way into it) and turned back. The shader made it from each region's own up before. The ship keeps how it
    lay as it comes in and is upright in the next region, so for a ship that had come in rolled (one that has pitched
    and turned is: `ShipController` turns it about its own axes) the bends stood round the way by that roll at the
    swap, and the tube's dark end lay to the other side from one frame to the next (the user's third play test,
    2026-12-19, with two stills a frame apart: "the most important problem is that the transition doesn't join: this
    second the wormhole still lies this way, the next it has suddenly become that"; their recording has the one jump
    3.0 s into the ride, at the swap). A ship flown in level showed nothing, which is how the films made of the ride
    had missed it: filmed on its back, the picture's step at the swap was 3.2 times a frame's usual one before and is
    1.1 times now; banked 70 degrees and pitched 20, 3.5 before and 1.2 now. The ride's clock and the walls' run go on
    over the swap to the millisecond as well (`WormholeRide.carriedOver`; `TakeOver` sets the run after its first
    `LateUpdate`, which had run the walls on a frame's worth as in a ball at rest). The ride's line in the log says
    how the ship lay (`pitched .. rolled .. deg`).
    Going in is the ball's picture opening out. On a ride the tube is seen folded toward the way flown (`Look.seen`; a
    fold f: what lies at the half angle whose tangent is e^f t shows at t, a Moebius map of the sphere, so nothing in it
    is sheared and it has no edge) by `FoldSeen` (0.6) as the ship is taken, which is how the ball has it from where the
    ride begins (the ball's middle is pressed 1.76 times there, 0.38 radii before the mouth), and that fold goes within
    2 s (`SeenMs`), on as it did while the ball grew and at rest at the end: the tube opens out round the ship. In the
    first 0.3 s (`ShownMs`) a ray's place in the tube moves from where the ball's light has it to where that fold has
    it, one picture all the while (the two laid over each other for those 0.3 s showed every star twice), and what else
    is on the screen, this region bent round the ball, goes over to the tube. The walls run on from where they were in
    the ball (`WormholeView.flowed`, handed over the swap too) at the pace they had. They are the sky left as they come:
    nothing of the other region's colours shows in the first 1.3 s. From then to 4.0 s they go over to the sky ahead
    (`Look.mix`, 0.69 at the swap), the one sky laid over the other, neither tinted. Coming out (`Ahead`), the sky ahead
    as it is comes up the tube with all that is in it: from 3.3 s to 5.8 s, from 10 radii down the tube (lost in the
    dark there) to the camera, ever slower (`Look.near`). It is a wall of the tube as well, but all of that sky once
    along it, drawn out along the way flown 3.1 times (`Stretch`, as much as the bands are: its sides long beside the
    ship, what lies ahead small down the tube), and the walls of bands go over into it half a band's length behind where
    it begins. So a band of sky laid again and again never goes over into a sky that lies once in the same place, which
    is what the rings were. From 3.4 s to 4.9 s the tube's bends and folds go (`Look.bent`), from 4.6 s to 5.6 s the
    dark it is lost in draws back down it (`Look.lost`; the last of it, a spot in the middle of the view, goes out
    before it is a black bead on what lies there), and from 5.0 s to 6.8 s the stretch goes (`Look.tube`,
    `Look.stretch`), at rest at the end: the arrival, a third of its size in the far end of the tube, comes out of the
    dark there and grows to where it is, and at a stretch of none the passage is the screen behind it (`placed`: the
    depth is the scene's again). The bends first, all of them: a bent tube hides its own far end, and what lies straight
    ahead showed round that hidden end, a station drawn in to a point and a planet with corners (films, 2026-12-18).
    From 5.1 s to 6.8 s that sky goes from the dark it has in the ball to its own light (`plain`); its sun, its planets
    and what is solid are in their own light from the first (dark with the sky, a planet's dim side was a black blot
    that came to light where it stood: fading in once more). What of the level is see-through (its fog, its motes, the
    sun's glare) comes back in the last 0.4 s (`arrival`). Nothing in all of it is laid over the picture and faded in,
    and there is nothing to fly out of.
    What that sky is made of (`Ahead`): the region's picture with its sun and planets (`WormholeView.Around`, a cube map
    drawn a side a frame from the swap on, `DrawAround`: they are see-through, drawn after the screen's own copy of
    itself, which has none of them), and over it what is solid where that place is on the screen (the level, drawn
    behind the passage: its station, rocks and ships, told by the screen's depth; never what is nearer than the ship
    flown, and going out toward the screen's edge while the sky is drawn out, when the view holds more of it than the
    screen does). Its stars are put back as points like the walls', none in front of what is solid or of a sun or planet
    (told by where `Around` and the sky alone differ). `Around` was made for a view that held more than the screen: with
    the sky alone there the Void's planet, half off the screen, was cut off straight where the screen ended (frames of
    the ride into the Void, 2026-12-18). It is drawn under the level's own lights (`WormholeRide.Place` sets them for it
    and back, `WormholeLights.Blend(1, 1)`): drawn while the lights were on their way over, its planet was lit from
    another side than the screen's and showed its night side there. After the ride it is what the mouth come out of
    bends of this region, and that mouth's ball shows the tube with this region's sky, as every ball does. A sky lies as
    it does in its own region (`_Other`, the ride's join), so nothing has to turn into place. Both skies are in the tube
    on both sides of the swap, each without its sun and planets: going in, this region's is `WormholeView.Sky` and the
    other end's `Remote`; the ride takes both over the swap (`HandOver`, `TakeOver`), where they change places (the sky
    flown into is the next view's `Local`, the sky left its `Remote`). The frame of the swap shows the picture of the
    frame before it (measured on the films: no change).
    The light on the hull goes over on the way in (`WormholeLights`, `Look.light`, 0.6 s to 2.8 s): the two regions
    light it differently (another sun from another side, of another colour), and with each level's own lights the lit
    side jumped across and turned the next sky's colour in the one frame of the swap. So the scene's two lights,
    GoF2/Hull's globals of them and the rim colour are those of the region left blended into those of the region ahead,
    the other region's directions turned as the ride joins the two; and what the hull shows of a sky itself (its
    reflection cube map, the URP reflection, the sky's ambient light: each scene's own, not to be blended) is gone by
    1.5 s and the next region's comes over 2.2 s after the swap (`Look.lit`, 0 at the swap), so the swap changes nothing
    that shows. The level's motes (SET_STARS, `SpaceLevel.Motes`) fade with its fog: they hung in the passage like
    pebbles.
  - The ride (`WormholeRide`, clock `WormholeTimeline`): 3.0 s in, 4.0 s out (the request's "a few seconds' crossing").
    On the way in the ship flies on as it flew, the way it was heading and the way up it was, wherever in the mouth it
    is (the user, 2026-12-18, of a ship that had come in aslant and was turned toward the middle: "fix the slanted
    fly-in, being set straight looks very odd"; `SeamlessWormholeTests` holds its heading to half a degree); the camera
    glides behind it in 1.3 s (`GatherMs`), and the passage takes over from the ball within 0.3 s (it lies round the
    ball's middle at first, round the way flown after 0.7 s, `AxisMs`).
    It flies there by itself, whatever it came in with (`WormholeRide.Settle`; the user's first play test of a build,
    2026-12-19: a ship that flew in boosting sat far ahead in the view all the way through, the boost's look and sound
    still on, "it has to be set back, the boost taken off and its sound faded out"; and a cloaked one kept its cloak,
    "it has to drop the cloak itself, as the seamless jump does"). As before the seamless planet jump, a boost winds
    down through its own closing sixth and its sound fades (`FlightModel.WindDownBoost`,
    `PlayerEngine.FadeOutBoostSound`), and the cloak comes off through its own closing fade (`PlayerCloak.Disengage`: 2
    s at most, over before the swap, where the next orbit's ship has none on; `PlayerCloak.Use` does nothing while a
    ride runs). The autopilot ends, and the navigation is held from the mouth to the arrival (`Navigation.HoldForRide`,
    `RideHeld`: no fast-forward, cruise or cruise drive, nothing to interact with). What put the ship far ahead: the
    chase camera trails a ship by its speed (`ChaseCamera.SteadyPose`), and the ride took its place behind the ship, for
    both halves, from the speed the ship came in with, a boost's or the cruise's 5x; it is the place for the ship's own
    top speed at most now, the ship slows to that speed as the camera gathers there, and the view narrows to its own
    width with it (a boost's wider one stayed, and jumped at the swap: the next orbit's camera has no boost to show).
    `SeamlessWormholeTests` flies in boosting and cloaked.
    What still shows of the ball meanwhile is what
    showed from outside, seen from where it was seen and from ever nearer, never from the mouth itself (there the
    light's way has all of what lies through it in a line). In the middle of the passage, in one frame, the original's
    ride runs (the story's step, the session's fields) with `SpaceLevel.SwapScene` in place of the load; the skies go
    over with it, so the passage goes on as it was. It ends at the original's arrival point; the launch camera counts as
    running until then, so the radio, the scripts and the controls wait as they did. The level's script holds still on
    the way in (`SpaceLevel.WormholeRiding`), and nothing hurts the ship. Once the passage hides the region, the rest of
    the way in is flown 30 km off from it: a missile chasing the ship had exploded in the passage. The engines' plume
    goes along on that leap (`WormholeRide.Carry`: its particles live in the world; left where they were, and that
    frame's flung off by the leap, the engines were dark for one frame in the middle of the passage;
    `SeamlessWormholeTests` holds the plume to the ship).
  - The swap's frame (the user's play test, 2026-12-19: "there is a clear hitch in the crossing, it isn't smooth; it
    must be the preloading"; it was: unlike the planet jump, the ride prepared nothing of its arrival but the two
    skies). Measured in the Editor (batch mode, 640x480, Mixed collision, real-clock frame lengths, a normal frame
    1.3 ms; never in a player: there the ride's own line in the log says it, below). Before: two or three slow frames
    in a row, 40 + 60 (+ 25) ms to an orbit seen before and 70 + 97 + 34 up to 139 + 156 + 87 ms to a new one, and
    three to five more of 40-60 ms right after the ride where a wormhole opened again (the Debug page's). Now: one
    frame of 34-38 ms (48-118 ms to an orbit new to the session, then 23-26 ms), 20-47 ms as the ships come, nothing
    after the ride. What does it:
    - `WormholeView.Prepare` reads the arrival ahead while the hole is in sight (`OrbitBuilder.WarmArrival`: the
      station, the jumpgate, the asteroids, the sun's and the planets' pictures, the reflection cube; `ModelWarmup`:
      `Resources.LoadAsync`, a mod's or a skin's template one a frame) and has the collision hulls cooked on worker
      threads (`HullCollision.Warm`: `Physics.BakeMesh` in a job, `Cook` takes its result or waits for it). The swap's
      frame had read them from disk and cooked them itself (the cooking warning in the user's Player.log).
    - The arrival's ships (`Traffic.Setup`'s `spread`) come from the fourth frame on, one a frame, each once its model
      is read (asked for in the frame after the build: asked for in it, the scene's synchronous load waited for them
      all; `SpreadPatience`: read on the spot after 180 frames). No plan of them is made ahead as the planet jump
      makes one (`HyperJump.Prepare`): the ranks, the story's step and the session's fields it is drawn from change at
      the swap.
    - A picture's texture (a cube of 2048 a side with mips and depth, over 200 MB: making one took 40-55 ms) is kept
      30 s for the next picture (`WormholePanorama`'s spares, `Take` / `Tick`): the swap let one go and made another
      in its one frame, a hole opening after an arrival made three. The arrival's own picture is begun in the third
      frame out (`AroundFromFrame`). The Debug page's wormhole opens once the mouth behind has closed
      (`WormholeView.Leaving`, 6 s at most) and takes that one's.
    - The sky's ambient probe (`SkyReflection.Update`, six read-backs) is taken once, not twice (`SetupSky`'s `ambient`:
      a level swapped in gets it in `OnSwapped`, when its scene is the active one); the next orbit's tables are read
      400 ms into the ride (`TablesMs`), no longer in the leap's frame.
    - Left in the swap's frame: the level's build (`SpaceLevel.Awake` and its instantiations), the old level's
      destruction, the kept HUD taking the new level (UI Toolkit's layout, 12-15 ms). The first crossing of an Editor
      session has two more frames of ~80 ms as the ships come (`NpcShip.Update` alone 51 ms of its own in the plain
      profiler: taken for the Editor compiling it on first use, not checked in a player).
    - `WormholeRide: out. Frames (real ms): in worst .. (at ..), the swap .. then .., out worst .. (at ..), mean ..` in
      the log after every ride (`WormholeRide.Frames`): the real lengths of its frames on that machine.
    - Never measure this with `-deepprofiling`: it ran the machine out of memory (2026-12-19). The plain profiler
      with `Profiler.maxUsedMemory` capped, or the ride's line.
    The HUD is kept as in the planet jump's swap (a new one made the frame ~280 ms). The Void's planet (size and turn
    drawn at random at every build) is that of the layout the mouth flown into made ahead, as its arrival point is
    (`WormholeRide.CarriedVoid`); built anew, two planets showed across the screen's edge.
  - The original's cut stays for the option off, VR, a device that can't draw it, the end of 42 (the script fades to black
    first) and a co-op follower (the leader's move takes it along).
  - Tests: `WormholeOpticsTests`, `SeamlessWormholeTests` (an event's, the story's 24 into the Void and back, a ship that
    comes in boosting and cloaked, the Debug page's wormhole that stays, the arrival read ahead with its hull cooked
    and the ride's line in the log, a ship that comes in all but on its back (the way down the tube and what its bends
    are laid by stay where they were, to the eye, to half a degree over the swap), a ride in a hosted session (the
    same ride and swap; the arrival is the session's orbit, run by the player as the first one there), the option).
    For flying it by hand: the pause menu's Debug page, Actions, "Wormhole test" (docs/notes/debug-tools.md): a
    wormhole that stays open, and one leading back at the other end.
- **Alien orbit** (`Session.VoidOrbit` = station −1, the Void's home, `OrbitLayout.alienOrbit`): the Void station
  (`station_void`, collision 1001, plus the remake's 400 m boxes for the outer blades and lower spire the 1001 volumes
  miss at its held 13.6 km pose, `CollisionVolume.VoidStationExtras`, #37; battlestation after the Valkyrie add-on,
  collision 1003 as the original's `PlayerStation::PlayerStation` (the remake gave it 1001); none at index 43-83 / ≥
  154), sky `nebula_010` + `stars_002`, the orbit planet `planet_void_big`, Void asteroids around (−30000, 0, 30000)
  (Void Crystals), fog tint 0x9274d4, arrival at (0, rand(20000) − 10000, rand(50000) + 170000) facing the station; the
  station is lockable as 415 "Void" (distance only, no autopilot, not in the menu), no docking, the Khador Drive
  straight back to `Session.VoidReturnStation` (the Khador Slipstream flies in and out too: star-map.md "Interstellar
  space") unless a mission blocks jumps (`MGame::UseKhadorDrive` 0x1a9480 has no
  Void rule; the remake refused it through the main story until #26); traffic 2+ Void fighters (`TrafficPlan`); music
  145 / 136 (`StoryAssets.voidMusic` / `voidBattle`).
- **Void invasion** (Status+0x7c / +0x80): at the attacked station (and coming out of the Void, not at index 42) 2-5
  Void raiders from the wormhole and ≥ 2 freighters; every 45 s (10 s at index 41) dead Void ships come back, at the
  wormhole at the attacked station, around the player in the alien orbit and coming out of the Void
  (`Traffic.UpdateAlienAttackers`); from index 32 to 44 every 10th departure elsewhere re-rolls the attacked station
  (`Story.OnDepart`, a random visible system, not 10 / 15); −10 from 42 / 45. Void ships drop 1-3 t Alien Remains.
- The index-43 menu backdrop (the ending's) adds the beer / bra statics 0x37d0 / 0x37d1 (`MenuBackground.SpawnStatics`,
  `StoryAssets.menuStatics`). The original puts them at the origin (`Level::createScene`: the PlayerStatic position args
  are 0 in the machine code; `PlayerStatic::update` moves nothing), inside the station and too small to see (the beer
  ~11 m, the bra ~26 m, the camera km away); remake pick (`EndingDrift`): they tumble across the camera's view on a
  camera-relative path, 45-70 m out, 22 s per crossing, the beer from 6 s, the bra 11 s later, again and again. The only
  prologue sky exception is index 0 in a story level (`Level::createSpace`), already built.
- **Station scale** (remake, experimental, 2026-11-15, the user's request: "the stations are very small"; Options >
  Gameplay "Station scale (experimental)", `Settings.StationScale`, key `stationScale`: Original / 1.5x / 2x / 2.5x / 3x /
  4x / 5x / 6x, `OrbitScale.Choices`; not in the Game experience presets; single player only: `OrbitScale.Chosen` is 1 in
  anything of a session). `OrbitLayout.Build` stores the scale (`stationScale`) and the station's reach R
  (`stationReach`: the farthest point of its collision volumes + 15 %, a mod model 0.6 of its size, at least 10000); a
  layout is `Scaled` with a station object, a scale > 1 and outside interstellar space, else everything below is the
  identity. **Game coordinates stay the original's everywhere** (layout, story levels, traffic plans, event graphs); the
  map `OrbitLayout.Place` / `OrbitScale.Place` is applied where a station-anchored position becomes a Unity one
  (`OrbitScale.ToUnity`) and undone where a Unity position is read back for the original's coordinates
  (`OrbitScale.ToGame`). The map is radial about the station: r x F inside R (whatever stood against the hull stays
  there on the grown hull), eased between R and 2R, r + 1.5 (F - 1) R beyond (the orbit pushed out by the station's
  growth: distances along the line from the station stay, across it they grow by r' / r, e.g. 1.5x at 250000 units
  with R 30000 at 4x; a group far out keeps roughly its spacing, the gap between hull and gate / asteroids / a battle
  stays the original's). Not mapped: offsets from a ship or object, speeds, ship-to-ship and combat ranges; a distance
  from the station maps with `OrbitScale.Radius` (the dock range: `SpaceLevel.DockMeters`). `OrbitScale.Current` is the
  orbit in use (`SpaceLevel` and `MenuBackground` call `OrbitScale.Use`; the docked station scene clears it unless docked
  in orbit EVERSPACE 2's way). Structures grow by F about their own origin (`OrbitScale.Structure`, volumes
  `CollisionVolume.Scaled` / `OrbitScale.StructureVolumes`, points on their hull x F): the station
  (`OrbitBuilder.SpawnStation`, its volumes in `AddObstacles`; the Obstacle cube and the hull colliders follow the
  transform), the jumpgate (`SpawnJumpgate`, `OrbitLayout.JumpgateRadius` x F), the outposts, the Mining Plant, mobile
  stations, story platforms and wrecks; ships (capital ships too), asteroids, crates, mines, the wormhole and gas clouds
  keep their size. Each asteroid is placed on its own (`SpawnField`), so none lands inside the grown station. Also
  scaled: the fog's end, the flight camera's far plane (+ 3 (F - 1) R) and the menu camera's, the arrival poses
  (`ArrivalPose` / `PlanetArrivalPose`, Loma's + 40000 included), the undock point, Coromesk's start, a failed drive
  jump's spot. Coromesk (103, story, campaign > 0x54) counts as a station orbit with the Mining Plant at the origin
  (`OrbitLayout.originStructure`, its reach from static volume 2000). Per area:
  - `NpcShip` maps every spawn and route point itself (its `ToUnity` / `ToGame` are OrbitScale's): a `SpawnSpec.position`
    is always the original's, a spot taken from the scene goes back with `OrbitScale.ToGame`. `NpcShip.IsStructure`
    (`SpawnSpec.structure`, a station pad port, a fixed object named "station" (not "battlestation"), "platform" or
    "plasma_array") grows the model, its collisionId volumes, hit radius, wreck, explosion and docking points
    (`NpcShip.StructureScale`; its root transform stays 1); never call `OrbitScale.Structure` on such an NpcShip again.
    `SpawnSpec.placedOn` (and a capital part's host) puts a part at its host's spot + its offset, grown with a structure
    host (outpost turrets and guards, battleship turrets).
  - Story levels use `At(game)` (= `OrbitScale.ToUnity`) for absolute spots and keep `ToUnity` for offsets;
    `CutsceneCamera.LookAt(game)` stays the plain conversion (absolute cameras go through `LookAtUnity(At(...))`).
    Spots on a grown hull (Errkt's freighter on the mother ship's arm, the battlestation's turrets, 157's Valkyrie
    blasts) are hull offsets x Factor; 42's / 80's / 157's shots frame the grown hulls; 158's helper speed covers its
    longer path in the original 30 s.
  - Navigation: the gate landmark, the asteroid field and route / event waypoints mapped; `Navigation.ReachUnits` maps the
    fast-forward / lock stop distances from the station (Unradius) and the gate (/ Factor). The gate jump's shot (ship
    start, camera, trigger, back-out, speeds) is x Factor, timing unchanged. `Wormhole.SetPosition` maps, `GamePosition`
    gives the original's; its 40000 size and pull stay.
  - Events: `EventHost.ToGame` / `distance(...)` / `on near` read original coordinates; cutscene and order places map.
  - Free-flight traffic, freelance targets, loot, mines, gas clouds (their size kept), hazard zones, conductors (reach x
    the local stretch), mod lanes / pads / props map their points; Junk removal's time limit grows by the extra flight.
  - Expected at high scales: flights across the station take longer (73's approach about 3x at 4x; 91's wreck may break
    up before the player arrives, cosmetic); battlestation turrets, fires and blasts keep their own size on the grown
    hulls; the original's own NPCs started at the station (48's escorts) still start inside it and steer out.
  Tests `OrbitScaleTests`, play mode `StationScaleFlightTests` (five free-play orbits and the story spread at 4x: no
  error, the station 4x, nobody starting inside a grown structure).
