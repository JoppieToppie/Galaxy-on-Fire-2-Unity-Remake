# Mods: world

Notes moved from `CLAUDE.md` (its index lists every notes file). Code comments citing `CLAUDE.md "<section>"` mean the section or bullet of that name here.

## Mods (remake-only)

- **Renaming places** (2026-12-01, a Discord request: names set by quests): `Data.PlaceNames` (a station's / system's
  name given in play, saved as `SaveGame.placeNames`, cleared by a new game) is written into every database at the end of
  `Database.Load` and into the loaded ones (tracked weakly) at each rename; each Load notes the tables' own name, which
  a rename without a name restores. `/rename [players] <station | system> <number | mod:id> [name]` (admin; Order.Rename
  39, applied on each target's game: in a session only the players online then get it, a joiner sees the own names).
  Graphs use it through their Command node. Test `PlaceNamesTests`.
- **Systems that come and go** (remake mods, 2026-10-18; a user's request: a system shown only while a mission runs):
  systems.json `"available"` (new systems and overrides; `ModUnlocks.SystemAvailable`, each condition read once a frame)
  shows the system while it holds and hides it while it doesn't, whatever was revealed; the command `/system [players]
  <system> <show | hide | reset>` (NetAdmin Order.System 32, `NetAdmin.ParseSystem`: number, "mod_id:id" or the whole
  name), the quest step `system` (field kind `QuestFieldKind.System`, the builder's system picker) and the graph node Show
  / Hide System (`EventSystemAction`) set `Session.SystemShown` (saved as `systemShown`, a mod's system by its key), which
  wins over the condition until reset (`GalaxyMap.SetShown`). `GalaxyMap.Visibility` returns the effective map: a copy of
  `Session.SystemVisible` (the revealed state, what is saved) with those applied (`GalaxyMap.Forced`), so a hidden system
  that comes back is as revealed as it was; a placeholder system (`ModWorld.IsMissingSystem`: past the original 34 and
  no mod that is on adds it, "?" at -1000 on every axis) is never shown, revealed or not, also on the builder's map (it
  zoomed the overview out to frame it, with no mod installed too: the registry keeps the numbers); routes, jumps, the
  lounge and the Wanted board follow it. The star map keeps its
  own copy and always shows the player's own system. A player in a system hidden on purpose (`GalaxyMap.ForcedHidden`) gets
  a HUD message and 4 s of game time later a stream-out arrival at `GalaxyMap.FallbackStation` (the nearest system on the
  map along the gate routes: its gate station, else its first; else the station last docked at, else the first visible
  system's, else Var Hastra) (`SpaceLevel.UpdateHiddenSystem`; not in cutscenes, jumps, the launch camera, death, the Void,
  an arena, a story orbit or the Mod Builder's own work); docked there nothing happens until the launch. The Mod Builder's
  Systems page has the condition ("On the map only when"). Stations have no condition of their own.
- **Systems and stations** (`ModWorld`, systems.json / stations.json): new systems after the original 34 (a race template,
  map position, sky, gates both ways, `gateStation`), new stations after the 135 (at most 7 per system, `looksLike` = the
  original station whose model / collision it uses, `StationLook` in `OrbitBuilder`), overrides; registry kinds System /
  Station; placeholders for a mod that is off (`ModSaves.FixWorld` docks a save there at Var Hastra). The Void's invasions,
  the ticker and random lounge stations skip mod / placeholder systems.
- **Station models, planets, suns** (`ModStations`, `ModBackdrop`; stations.json `model` / `modelSize` (largest extent, game
  units, default 40000) / `modelYaw` / `modelCentre` / `materials`, `collision` box | sphere | none or `volumes`, `interior`,
  `planetTexture`; systems.json `sunTexture` / `sunColor`; new or override, `ModWorld.StationModel`): the GLB loads with the
  ships in the background (`ModStations.LoadAll`, its own `TimeBudgetPerFrameDeferAgent`, textures through
  `ModMaterials.PreloadTexture`, the planet / sun PNGs too; `ModLoading` waits for it) into an always-visible AssembledObject
  template "modstation_NNN" (pack "mod", registered in `db.Assemblies`; `AssembledObject.LoadPrefab` hands it out); scaled to
  modelSize, turned, its bounds' centre at the origin; its glTF node animations loop like a ship's (`ModGltf.LoopAnimations`,
  2026-11-02: the GoF3 Systems mod's turning gate rings and moving station parts stood still, glTFast's clip played once).
  `OrbitBuilder.StationAssembly` / `AddObstacles` use it once built
  (`ModStations.Built`; else the looksLike original and its collision.json volumes): volumes from the placed model's bounds
  (`ModStations.Volumes`, axis-aligned) or the listed ones. `SpaceLevel.StationDockRange` = max(16000, radius + 6000) and
  `UndockPoint` z = max(10000, radius + 3000) game units for a mod model (radius = the obstacle's cubeHalf − 5000; NetTeleport
  uses it too). `StationLevel`: `ModWorld.InteriorRace` picks the hangar and bar. Backdrop: texture names "mod:<id>|<path>"
  (`ModWorld.PlanetTexture` / `SunTexture` in `OrbitLayout.BuildStarSystem`) make copies of planet_000_big / sun_000 with the
  PNG (`ModBackdrop.Material`); `sunColor` 1 = LIGHT0 1.5. `ModMaterials` clears its cache itself when the mods change
  (`Check`: ships, stations and backdrops share it). Example: `Modding/Examples/frontier_systems` (Kepler Prime's GLB from
  primitives, its banded planet, a Nivelian interior, the sun). Verified in Play mode: the model in its orbit at 2.5 km, the
  planet behind it, the sun, a ship placed inside pushed out to the box face, Dock offered there, the Nivelian hangar docked.
  A sun PNG with a bright glow out to its edge blows up when the sun swells near the screen centre: the originals fade to black
  well inside the edge (the guide says so).
  **Uninhabited systems, a station's own race, dock range, a system's asteroids** (2026-12-01, Discord requests):
  systems.json `"traffic": "none"` (`ModWorld.NoTraffic`, counted as `ModTrafficOnly` too): `TrafficPlan.Build` returns
  nothing past the Void's orbit, so no patrols, freighters, raids, pirate events or cruise encounters; event graphs'
  spawns still come; the builder's system page "Uninhabited" (`ProjectSystem.NoTraffic`). stations.json `"race"`
  (`ModWorld.StationRace`, `RaceOf`: a word, 0-3 or a mod race): the lounge's visitors and sellers
  (`AgentGenerator.LoungeRace`, every place that read the system's race), the hangar / bar when `"interior"` is absent
  (its look race), and the star map's planet row shows its emblem (`StarMapOverlay`, planets now have a raceIcon). Orbit
  `"dockRange"` (game units, >= 500; `OrbitSpec.dockRange`, `SpaceLevelWormholes`: over the model's size + 6000).
  systems.json `"asteroids"` (`ModWorld.SystemAsteroidsOf`, an orbit spec parsed from `{ "asteroids": ... }`): applied by
  `OrbitLayout` before the station's own orbit, so the orbit's fields win one by one; `ContainerModels` preloads its
  models. Not done: a mod's own asteroid fragments (the game's of its `type` still fly).
  **Flight waypoints in mod hangars** (2026-12-01, Torch's GOF3D hangars: ships clipped through walls): a hangar's
  numbered `route_N` markers (`Room.route`, read like parked_N, also from the builder's "+ Flight waypoint") become
  `HangarLane.via` (`StationLevel.CustomLane`); `HangarFlight` adds them as control points after the point inside the
  gate, at their own heights, before the pillar avoidance and the corner down to the pad; departures run the same path.
  **Interiors' lamps and visitor glow** (2026-12-01, Discord requests): interiors.json `"lights"` (true or a factor;
  `Def.lights`) keeps glTFast's KHR_lights_punctual lights in `ModInteriors.Build` (shadows off, intensity x the factor,
  range x `scale`; they were all destroyed); a bar's `"visitorGlow"` (PNG) / `"visitorGlowColor"` make
  `StationLevel.CustomGlow`, a copy of the race's glow material (`_MainTex`, `_Color`), made once per bar def.
  **System jumpgates** (remake, 2026-10-25, for GoF3's systems; systems.json `"jumpgate"`: model, size (default 15000),
  yaw, radius (default size / 2), materials; `ModWorld.GateModelOf` / `GateKey`): a `StationModel` with `gateSystem`,
  loaded by `ModStations` with the station models as "modgate_NNN" (category level; `Template`, `IsStationAssembly`);
  `OrbitLayout.ModJumpgateAssembly` / `JumpgateRadius` and `OrbitBuilder.SpawnJumpgate` (the race's gate while it isn't
  built). No `_jump_anim_add`, so `SystemJump.PlayGateJump` plays no flash. Tests `ModWorldTests.ASystemsOwnJumpgate`.
  **Star map planets** (remake, 2026-10-23, the user's request): stations.json `"mapTexture"` (an image wrapped round the
  map's sphere; `StarMap.ApplyModPlanet` swaps the planet mesh, whose UVs are one 0.2 x 0.2 cell of the
  galaxymap_planets atlas, for a generated UV sphere of the same radius (`WrappedSphere`, equirectangular) with a copy of
  the map material, still lit by `LightBySun`), else a `"planetTexture"` there as a disc facing the map camera
  (`FaceDiscs`, a copy of `ModAssets.fxAlpha`, the sphere's renderers off), else the game's planet; `"mapRing": true` adds
  `AddPlanetRing`'s copy of planet 9's ring (`ModWorld.MapTexture` / `MapRing`; the map image is preloaded with the other
  backdrops). The example's Kepler Prime has both (`textures/kepler_prime_map.png`).
  **Star map system scenes** (remake, 2026-11-22, the user's request: the GoF3 Systems mod's systems as Galaxy on Fire 3's
  map shows them; another player's take hung pre-rendered pictures by a Lua script): systems.json `"mapScene"`
  (`ModWorld.MapScene`: model, camera, fov) and stations.json `"mapArea"`. `ModStations.LoadMapScene` loads each model
  once per mod and file with the station models (the loading screen's steps); `StarMap.BuildMapScene`
  (`StarMapMapScene.cs`) copies it into the system root, finds `map_camera:` / `map_target:` / `map_up:<camera>`
  (positions only: no axis convention to get wrong) and each station's `map_area:<area>`, hides the planets' renderers and
  orbits, and `UpdateMapScene` turns, scales and moves the scene each frame so its camera is the system view's
  (`SystemCameraGame` looking at the sun, world up), sets the camera's vertical fov to the scene's and the near plane to
  0.5, holds each planet object on its area (rings, names, picking, travel unchanged; a station without one at the
  target), fades the scene in over the last quarter of the zoom (`GoF2/ModUnlit` `_Fade`; the other suns, the galaxy
  background and the wormhole off from half way), and maps the drag's yaw / pitch to a lean of at most 6 degrees about
  the target that springs back (0.9 a 60 Hz frame; GoF3 leans its map with the device's tilt); picking an area turns
  nothing (`autoRotate` ends at once). The materials: glTF extras `"unlit"` (`ModGlbImages.Unlit`,
  `ModMaterials.UnlitFromGltf`, `Resources/GoF2Mods/ModUnlit.shader`: GoF3's map terms worked in gamma, its
  BlendStateDescriptor blends, depth write, cull, the blended ones at Transparent + layer). The GoF3 importer's
  `tools/gof3_map_scene.py` writes the whole galaxymap_000 scene as one GLB (cameras from the decompiled
  `GalaxyMapCameraController::setStarFocus` and each sector's galaxyMapCamRotation; see its docstring) and the fields.
  The fade is per renderer (`SetFade`, a MaterialPropertyBlock: the galaxy's copy shares the materials). GoF3's two
  colorize modes (`_ColorizeMode`: its Options 2 tint, Options 1 multiply: the black hole's swirl) and its LDR framebuffer
  (each fragment clamped to 1: no bloom off the additive layers). **The galaxy view's nebulae** (the user's request, after the
  other player's nebula script): for each map scene model shared by three or more visible systems, `BuildMapGalaxies`
  copies it with only its `map_galaxy` node on (the GoF3 importer puts GoF3's nebula sheets there) and fits it onto their
  suns (`FitOntoSuns`: each system's `map_target` node on its sun, least squares in the two axes its stars spread along,
  scaled apart, the third the depth at their mean, turned unmirrored); it fades out over the zoom into a system
  (`UpdateMapGalaxies`). **systems.json `"mapMarkers"`** (`ModWorld.MapMarkers`: ring, selected, pulse images; the
  overlay's `MarkerTex` via `ModRaces.Emblem`'s cache) on the system's sun in the galaxy view and its stations' rings in
  its view (GoF3's orange rings in the GoF3 Systems mod). GoF3's flow maps (`_FlowMap`, `"flow"` extras: the plasma storm's swirl) and
  AngleBlend (`_AngleBlend`, `"angleBlend"`: its sheets drew edge-on as white wedges on Incident Ash's giants without it).
  **Older map scripts** (another player's GoF3 map package and the Galaxy on Fire 3D mod's copies hang pictures in the system
  root, move the planets onto their marks and hang "GoF3 nebula layer n" in the galaxy view): `HoldMapScene` (each
  Update, after the scripts' patches, before the overlay) hides what else hangs in the system root while a scene shows,
  puts the planets back on their areas, and hides those nebula layers while the map scenes' own show.
  Tests `ModWorldTests.ASystemsMapScene` / `AMapScene*` / `MapMarkersNeedTheirImages` / `MapNebulaeFitOntoTheSuns` /
  `AnUnlitLookFromItsExtras`; the player check's `-gof2map` (`PlayerAssetsCheck.MapShots`, `StarMap.ShowSystemNow` /
  `ShowGalaxyNow`) shoots the galaxy view round the first system, the full map and each system's view with the overlay.
  **Station lore** (remake, 2026-10-25, the user's request; stations.json `"subtitle"` / `"description"`, new or
  override, translated as `stations.<id>.subtitle` / `.description`; `ModWorld.Subtitle` / `Description` /
  `StationsWithLore`): the subtitle under the planet's name on the star map, the description in a panel at the map's
  left while that planet is picked in the system view (`StarMap.UpdatePlanetLore`, `.planet-lore`), and up to three
  stations' lore of the docked system in the station ticker in place of the game's two random items
  (`NewsTicker.Build`). The ES2 importer writes them from ES2's locations.CSV (Windows-1252, "|~"-separated). Tests
  `ModWorldTests.AStationsSubtitleAndLore`. Verified in Play mode at Union Bridge (the ticker, the map panel).
  **Pirate-held stations** (remake, 2026-11-02, a modder's suggestion "systems that belong to pirates like Shima at the
  start, but constantly"): systems.json `"pirateHeld": true` (`ModWorld.systemPirateHeld`) or a station's
  `"orbit": { "pirateHeld": true | false }` (wins) = `ModWorld.PirateHeld`; `Data.PirateHold.Held` (not the Kaamo Club, not
  for `PirateHold.FreedSeconds` 1800 of play after a win, not saved) makes `SpaceLevel` run `KaamoSiege.SetupHeld` instead
  of the traffic: the Kaamo siege's outposts and pirates, docking / gate / Khador refused, radio 435 at 5 s and 439 on the
  win (no Kaamo call, state or mission count); multiplayer as the Kaamo siege (one runner, `NetState.SiegeWonRpc` accepts a
  marked station, its own news). Builder: Systems "Held by pirates", a station's orbit "Held by pirates" (as the system /
  yes / no). Tests `ModWorldTests.StationPadsAndPirateHeldStations`.
  **Pirate hideouts** (remake, a modder's wish of 2026-10-18: "pirate systems without stations like Alda, lawless is not
  dangerous enough"): systems.json `"pirateHideout": true` (`ModWorld.PirateHideout`) gives every orbit of the system
  `TrafficPlan`'s loot-orbit traffic (systems 32 / 33: 10-13 pirates with double hull, speed 3.5, around the player,
  nothing else; the system's `raiders` in the pirates' place if it names any) and leaves out what those systems leave
  out (pirate events, cruise encounters, fleet battles, quest targets). The stations stay unless their `orbit` says
  `"station": false`. Builder: Systems "Pirate hideout". Test `ModWorldTests.APirateHideoutSystem`.
  **Orbit layouts and map places** (remake, 2026-10-23, the user's request): stations.json `"orbit"` (`ModWorld.OrbitSpec`,
  `OrbitOf`; parsed with the rest, ores resolved in Apply) is applied by `OrbitLayout.ApplyMod` after the seeded layout:
  station (`hasStation` / `stationObject`: dock, `"nodock"`, none), docking pads outside (remake 2026-11-02, a modder's
  suggestion: `"pads"` like npcships.json's, `OrbitSpec.pads` as `SpacePoints` sets from `SpacePoints.StationPadBase`
  200000 + the station, `ModWorld.StationPads`; `SpaceLevel.SpawnStationPads` puts one model-less fixed `NpcShip` on the
  station, "station_pads", `ObjectDocking.StationPad` 5, `SpawnSpec.stationPort`: nobody's enemy, `Target.untargetable`,
  `LocalOnly` so every game builds its own; refused while the docking is restricted or pirates hold the station
  (`ObjectDocking.Refusal`); docked: `SpaceHooks.PadDocked`, the events' "on pad"), pirates holding it (`"pirateHeld"`,
  below), the visible jumpgate (a forced one at the spot
  `BuildGates` would roll for a gate orbit) and its position, `arrival` (`OrbitLayout.arrival`, first in
  `SpaceLevel.ArrivalPosition`), the asteroid field (`asteroidCount` 0 = none, also no autopilot entry; centre;
  `asteroidSpread` for `SpawnAsteroids`' cubes; type; `modOres` with weights: `OrbitBuilder.PickWeighted`, not the original's
  `PickOre`, which needs six entries), fog, the sun (`lightDirection` = -Direction(pitch, yaw), so the backdrop, light, flare,
  skybox `sunAligned` follow), the orbit planet's size / yaw / pitch, its own second light and ambient (`light2`,
  `ambient`: `planetLightColor`, `modLight2Direction` -> `OrbitBuilder.ToLight2`, the planet light and `_GoF2PlanetLight`;
  `modAmbient` -> `SceneAmbient`), its own `skybox` (`OrbitSpec.skybox`, in place of the system's in `OrbitBuilder`'s
  sky; preloaded with `BackdropTextures`) and `skyRotation` (`OrbitLayout.modSkyRotation`, Unity
  degrees, over the system's `rotation` / `sunAligned` in `OrbitBuilder`'s sky: 2026-11-02, the GoF3 Systems mod's sky as each
  GoF3 level turns it). The station stays the origin (everything around it
  assumes so); directions: yaw 0 behind a launching ship (the orbit planet's default), + to its right. `"mapPlace"`
  (`ModWorld.MapPlaceOf`) sets the planet's angle / radius in `GalaxyMap.SystemLayout` after its draws, so the other planets
  keep theirs. The builder's Stations page: Its own place on the star map, Its orbit (every field). The example's Rho
  Freeport has both. Tests `ModWorldTests.AnOrbitLaidOutByItsMod` / `AnOrbitWithoutStationOrAsteroids` and the errors. The builder's Stations page: the map
  image and the ring. Verified in Play mode: Kepler Prime's banded map planet lit from the sun with its ring, and with
  only planetTexture the disc.
- **Planet spheres** (remake 2026-11-04, the ES2 importer; stations.json `planetSphere` -> `ModWorld.PlanetSphereSpec`,
  `ModWorld.PlanetSphereOf`, `World.Backdrop.SphereMaterial`): a station's planet drawn as a lit sphere (GoF2/Es2Planet in
  Resources/GoF2Sky) in place of its quad, as big on screen as the quad's disc, placed farther (`SphereFar`), its pole on
  the quad's up, lit by the orbit's sun (`_SunDir` / `_SunColor`, a little ambient on the night side); no mirroring, no ring.
  The shader follows ES2's planet masters' compiled base-pass shaders: `_Look` 0 M_Planet_Desert (its latitude-stretched UVs,
  T_Planet_Rock_002_H_C_R with its detail layer, the overlay tone, the rim, the poles); 1 M_Planet_GasSmooth and 2 M_Planet_Gas
  (2026-11-06, es2_re planetmat: their bands, lerp(color1, color2, ...) overlaid, the hue turned about the grey axis by the
  spec's `variation` x 2 pi, `colors` linear through `SetVector`; GasSmooth with the desert's poles); 3 M_Planet_Cratered
  (grey: craters or rock by a sharpened noise, maps `surface2` / `normal2` for the rock); 4 M_Planet_Volcanic (its lava from
  the compiled emissive pass, added as `glow` so it shows on the night side, `_LavaGlow` 3 for ES2's LavaIntensity 10000 in
  its exposure; map `noise2`; the rock approximated from BaseColor / PoleColor: the dump holds no colour pass for it); 5
  M_Planet_Ice and 6 M_Planet_Water (their drifting clouds, maps `clouds` / `cloudsNormal`: T_Planet_Clouds_001 at x 8
  scrolling with `_Time`, coverage C^(1 / CloudsDensity), the preshader dividing; Water's floes over Color x T_Noise_009_M
  in `noise2`); 7 M_Planet_Earthlike (two land layers by a height, its seas under WaterLevel with their shore, clouds, icy
  poles; its colours the shader's own; its rivers left out). Every ES2 planet master has its look; Volcanic's rock is
  approximated (no colour pass in the dump). The atmosphere (2026-11-06, the spec's `atmosphere` colour): its own shell,
  `Backdrop.AtmosphereShell`, a child sphere of `AtmosphereScale` 1.04 x the planet in queue 2902, GoF2/Es2Atmosphere after
  M_Planet_Atmosphere_001's compiled translucent pass (the colour's hue turned by `variation`, toward the opposite hue at the
  terminator, sunlit; opacity thickest round the limb from (1 - |N.V|)^3.4); `Backdrop.Fade` fades it with its planet. Check: PlayMode `PlanetSphereCheck`. Landed 2026-11-06
  from the session that wrote it (uncommitted until then).
- **Station life** (remake 2026-11-04, the ES2 importer's station_life.py; stations.json `model` + `life` ->
  `ModWorld.LifeSpec`, `World.StationLife`, attached with the orbit in `SpaceLevelWormholes`): after ES2's worker drones
  (BP_SplineTraffic_WorkerDrones): drones (the `scene` of that name in the station's glTF) on loops round its structures
  (`Flight.TrafficLane`: spread evenly, two lanes the other way `laneOffset` to the right), and every ScanIntervalS one
  drone not welding and off its cooldown looks for a `spots` weld point within ReachM / ConeDeg of its heading (ES2 traces
  for one; the importer traces them beforehand), leaves its loop for it WeldOffsetM off the hull, welds WeldMinS..WeldMaxS
  with sparks and rejoins its place on the loop. In the model's own frame (children of its hull). Scenery only: no marker,
  no collision; not in the alien orbit or interstellar space. Check: PlayMode `StationLifeCheck`. Landed 2026-11-06.
- **Custom hangars and bars** (`ModInteriors`, a mod's `interiors.json`: id, type hangar | bar, model, scale, materials, fov
  (degrees), near / far (metres), ambient, lightIntensity, fog [r, g, b, end m]; hangar startYaw (Unity degrees), parkedMax,
  flights, cruise, gateSpan; stations.json `hangar` / `bar` = an interior key, `interior` still the race): the GLB loads with the
  station models (`ModStations.LoadInterior`), its glTF cameras / lights removed, its node animations looping like a
  station model's (`ModGltf.LoopAnimations`, 2026-11-28: the GoF3 Manticore hangar's drones), its `particles` (2026-11-29:
  `[{at [x, y, z] room metres, emitters [Data.CustomForkEmitter]}]`, each emitter a `ForkParticles` child of the template:
  Fork's cone birth along `axis` within `spread`, `speed`, `gravity` on room y, the size / colour keys as `EngineFx`'s
  trails, quads facing the camera stretched along their motion, GoF2/ModUnlit added in gamma
  (`ModMaterials.ForkParticles`); `burstEvery` + `burstCount` for Fork's burst-only emitters, rate 0, which GoF3's code
  fires; the Manticore hangar's welding sparks, romfs particles/hangar_red_sparks / hangar_shipwheel_sparks.psb); marker
  nodes by name, positions only (room-root
  space, Unity metres): hangar `pad` (required), `camera` (required), `camera_target` (default the pad), `parked_N`, `gate` +
  `gate_out` (the flights' lane: `StationLevel.CustomLane`, gateSpan default gate y ± 30, cruise pad + 40), `light`; bar
  `camera` + `camera_target` (required), `camera_start` + `camera_start_target`, `visitor_N` (at least one), `light`. A missing
  required marker = a warning and the race's room. `StationLevel`: `customHangar` / `customBar` replace the room, the pads
  (`PadPosition` / `ParkedPosition`: marker + `StationTables.ShipY`, no lift table), the parked slots / max (`HangarTraffic`),
  the lane, the camera (drift around the marker, LookRotation to the target, `SetCustomLens`), the key light / ambient / fog
  (`SetCustomFog`), the visitor slots (`SlotFeet`) and the bar camera (A / B from the markers; the sway turns about the camera
  spot, not the room's origin); HangarIndex / BarRace stay the race's for the parked fighters, glows, billboards and music.
  Example: frontier_systems' kepler_hangar / kepler_bar (primitives at the originals' scale: hangar 600 x 200 x 600 m, bar
  300 x 70 x 300 m). Verified in Play mode: both rooms built, docked in the custom hangar (the pad, a parked ship, the camera),
  the fly-in through its gate, the custom bar (visitors on the markers with their plates, the windows showing space); the
  visitors read as backlit figures as in the original bars.
- **Skies** (systems.json `"skybox"`: nebula / stars images, stars 0-2 or "none", nebulaBrightness / starsBrightness,
  rotation [x, y, z] Unity degrees; `ModWorld.Skybox` / `SkyOf`): `OrbitBuilder.SetupSky` (not for a nebula override such as the
  prologue's) sets GoF2/SpaceSky's `_NebulaMap` / `_StarsMap` with the keywords `_NEBULA_PANORAMA` / `_NEBULA_STRIP` /
  `_STARS_*` (`multi_compile_local`, so a build keeps all nine variants) by the image's aspect (2:1 panorama, 6:1 cube-face
  strip; else a warning and the game's layer), `_NebulaGain` / `_StarsGain`, and a fixed `_SkyRotation` when given (else
  the per-station R_sky). The shader samples the images directly at mip 0 (no baking; no seam at the panorama's wrap, the
  strip's faces kept half a texel in): panorama u = atan2(x, z) / 2π + 0.5 (+Z in the middle, +X at 0.75), v =
  asin(y) / π + 0.5; strip order +X, -X, +Y, -Y, +Z, -Z, each as seen from inside (up face: front at its bottom, down face:
  at its top). Images through `ModBackdrop.Texture` / `ModMaterials` (preloaded with the backdrops, `ModWorld.BackdropTextures`).
  Example: frontier_systems' 2048 x 1024 Kepler nebula (generated, seamless) over the game's star layer 1. Verified in Play
  mode: a labelled debug strip with a zero rotation (each face on its axis, upright, the up / down faces as documented), the
  panorama with the per-station turn, no seam. `"sunAligned": true` (remake, 2026-10-23, the user's request) turns the sky
  in every orbit so its +Y points at that orbit's sun (`OrbitBuilder.SunAlignedSky`, the supernova system's R_sky; a sun on
  game x takes game z for its side axis instead of a zero vector), a `rotation` with it applied to the image first; the
  builder's Systems page has it. Test `ModWorldTests.ASkyFollowsTheSun`.
- **A gate's own centre** (remake, 2026-11-11, for Chorus's jumpgate, a ring tunnel at one end of a 9.7 km frame):
  systems.json `"jumpgate"` `"centre": false` keeps the model's origin as the gate's middle (`StationModel.centre`, as a
  station's `modelCentre`; `ModStations.Build` skips its bounds-centring), so the jump sphere and the arrivals sit in
  the ring, not halfway down the frame. Test `ModWorldTests.ASystemsOwnJumpgate`.
- **Chorus planets** (remake, 2026-11-11, the user's request for Chorus's planets in the Chorus systems): planetSphere
  `"look": "chorus"` (`ModWorld.ChorusPlanetSpec`, `ParseChorusPlanet`; `Backdrop.ChorusPlanetMaterial`, GoF2/ChorusPlanet in
  Resources/GoF2Sky) from the compiled shaders of Chorus's two planet masters: **M_Planet03** (`kind` surface;
  MI_Planet_LocTRN's base pass, MI_Planet03c's with water and clouds): terrain / macro normal maps blended by the macro
  height over a threshold, the height (threshold blend, or the two by Terrain Macro Height Strength) into the CA_Planets
  elevation curve plus grunge, water under Water Level (exp(-depth x density) between its deep and shallow colours, the
  normal flattened by Underwater Normal Intensity), clouds advected by a flow map in two phases half a cycle apart
  (Unreal's flowmap blend), toward the rim (fresnel, or the clouds' cover) the normal flattened and the colour turned to the
  atmosphere's fresnel curve, an emissive atmosphere term (directional curve + fresnel curve + the clouds' glow, by the
  terminator (N.L x Terminator Tightness + 1)^2.2, dimmed toward the night side), then Unreal's default lit under the orbit's
  sun (Lambert, GGX, Schlick, Smith; `SampleSH` for the sky light); its switches (Has Water, Has Clouds?, Enable Macro
  Normalmap, Macro As Height Treshold, Roughness | Use Constant, Modify Shaded Specular) as flags, their defaults the
  master's (read off MI_Planet03c's compiled shader); its normal jitter (a 0.003 screen dither) left out. **M_Planet_
  SurfaceCheap** (`kind` cheap, unlit): diffuse and night maps and clouds blended by the sun on the normal-mapped surface,
  a rim and a "blue rim", InsideColor on the lit side; "Use Simple" its colours alone. The planet's UVs as Chorus's
  SM_Planet_Surface maps them (lon / lat about its pole: u = 0.75 - atan2(y, x) / 2π, v = 0.5 - asin(z) / π in Unreal's
  axes, the backdrop sphere's +Y), the tangent along u, the bitangent along v. The colour curves come as an image of rows
  (the importer evaluates the atlas's rich curves; clamped sampling); maps the spec lists in `"srgb"` are read as colour,
  the rest linear (Chorus's texture flags). **The atmosphere shell** (`"chorusAtmosphere"`, `Backdrop.ChorusAtmosphereShell`,
  GoF2/ChorusAtmosphere, the "Is Atmosphere Shell?" translucent pass): its glow comes from the view ray's closest pass by
  the planet's centre, from the surface out to AtmosphereHeightUU / PlanetRadiusUU of the radius, (1 - h / H)^exponent,
  none in front of the disc; coloured by the directional and fresnel curves by the sun's angle on the shell, added; the
  shell (scale 1 + 1.05 x that height) drawn from inside (Cull Front, Chorus's inward normals). Check: PlayMode
  `ChorusWorldCheck` (Temp/chorus_world_mod.txt names the built mod). Tests `ChorusPlanetTests`.
- **Chorus skies** (remake, 2026-11-11, the user: rebuild Chorus's skies "exactly as chorus does", then "do both": live and
  baked): a skybox's `"chorus"` block (`ModWorld.ChorusSky`, `ParseChorusSky`) is Chorus's M_Skybox_MASTER, decoded from its
  compiled pixel shader (MI_Skybox_LocRSA's and the variants with a fourth layer / without the gradient) and its preshader
  (each constant's parameter): gradient along an up vector, a star mask over Chorus's sky sphere (SM_Sphere, a UV sphere
  about Unreal's y: u = 0.75 - atan2(z, x) / 2π wrapped, v = 0.5 + asin(y) / π) through the CA_Skybox star curve, then up
  to four image patches placed by heading / elevation / scale / rotation, colour + (colour x emissive)^exponent laid over
  by alpha x opacity inside the patch's square (layers 1 and 2 both read Layer2_EmissiveExponent, as Chorus does), x
  OverallEmissive; its exposure compensation only cancels Chorus's auto exposure (left out). Worked in Unreal's axes
  (Unity's z, x, y, no mirror); the gradient and the layers read the sphere's inward normal (-view). GoF2/SpaceSky draws it
  under `_CHORUS_SKY` (`SpaceSkyCore.hlsl` `ChorusSky`, inside `Sky()`, so the slipstream's warp, the Khador rift (its
  shader has the keyword and the properties, `CopyMatchingPropertiesFromMaterial`) and the per-station turn work on it
  unchanged); `OrbitBuilder.SetChorusSky` fills it (the angles' sines / cosines: heading x 2π, elevation x -π / 2, rotation
  x 2π) where **Options > Graphics "Live mod skies"** (`Settings.LiveSkies`, preset key `liveSkies`: off on Low, on from
  Medium; unset it follows the detail distance, uncached, so a desktop player on Low still matches Low) is on. The
  skybox's `nebula` panorama is set as ever beside it: Low's sky and the one `InterstellarField` / `PlanetApproach` crossfade
  (they read `_NebulaMap`). Cost (estimated, not measured): about 6 texture reads and 150-200 ALU per sky pixel against
  the image skies' 2 reads: ~0.1 ms on a desktop GPU, twice that in the warp, ~0.5-1 ms on a mid phone (hence off on Low).
  The importer's `tools/sky.py` writes both (the panorama by the same formula in numpy). Tests `ChorusSkyTests`.
- **Layered skies** (remake, 2026-11-14, the user: "combine es2s methods with chorus methods for the skies", "one layered
  sky for all"; built from what EVERSPACE 2's compiled materials and scripts do, no ES2 file needed): the `"chorus"` block
  takes EVERSPACE 2's methods too. Stars: the mask's `channels` weighted (M_Skybox_Stars: r + g / 2 + b / 4, three star
  layers), `tiling` [u, v] (its sky sphere tiles 2 x 1) and `noise` (thinned by a 3D gradient noise over the sky, ^2.5:
  clusters; `SpaceSkyCore` `GradientNoise`). Layers (6 now, 5 vectors each, `_ChorusL{n}A..E`; D.x the kind): kind 0
  Chorus's image patch as before; kind 1 a tinted mask (M_Nebula_Hemisphere_Parent / M_Nebula_Local_Parent: a greyscale
  mask's channel x colour, added, brighter toward the sun by pow((dot + 1) / 2, 32) x `sunScatter` x the sun's colour,
  `_ChorusSun` / `_ChorusSunColor` from `OrbitBuilder.SetChorusSun`: the orbit's sun in the sky's frame, Unreal axes), placed
  as a patch (scale 2 = the whole sky), tiled / offset in it, with a gaussian `falloff` round its middle (q = (0, -1, 0));
  kind 2 ES2's gradient (M_Skybox_Gradient: saturate((dot(view, up) + 1) / 2 + Offset), Absolute folds it
  (1 - |2g - 1|), Invert flips it, smoothstep(GradientMin, GradientMax), Schlick's bias g / ((1 / bias - 2)(1 - g) + 1) as
  its preshader passes it, ^Power, colour over by it x opacity). `"base": true` (`_ChorusStarsB.w`) keeps the skybox's own
  layers under it (`BaseSky`: the game's cubes or the images, the Enhanced stars) instead of black. ES2's levels hold only
  the background in their sky level (Map_Skybox_S0XX: stars sphere, matte, a sky-wide nebula in some at intensity 0.2); its
  local nebulae are 3D actors in the location levels (221 in all, most levels two): see space-scene.md "Nebula clouds".
  Tests `ChorusSkyTests` (`Es2LayersAreReadAndPacked`; the compile test now also builds the plain sky).
- **Characters** (`ModCharacters`, a mod's `characters.json`: id, name (per language), portrait PNG, race, gender, mirrored,
  background, frame, replaces): `NetAdmin.ResolveSpeaker` takes a character by key "mod_id:id" (before the story speakers),
  else after them by id or name (any language), "x as Name" renaming; the spec is "-3 US rename US key" (`Events.SpeakerSpec`,
  which also parses the others: -1 face, -2 reader, ≥ 0 story). `NetAdmin.SplitSpeaker` finds the speaker's colon by trying
  each colon in turn (a key holds one). Drawn by `Portrait.ShowCharacter` (the PNG covering the 160 x 200 layers, background
  cover, top-centred; the game's background under it and frame over it unless off (the "frame" `portrait_frame.png` is a
  faint full-box scanline overlay, alpha <= 27, not a border; the background a dark half-transparent fill, seen only
  through a transparent PNG; the builder calls them Scanlines / Dark backdrop); `mirrored` flips): DialogueView
  (`Page.character`), the radio box (`Traffic.Chatter.character`), EventScreen's question and mission card, the lounge
  client and the Missions window (`EventMissions.Offer.character`; the character's race / gender pick the bar figure).
  `replaces` (a story speaker by name / first name / number): `Portrait.ShowSpeaker` draws the character instead, story
  included, and `StoryTable.SpeakerName` gives its name when it has one (every header, the radio, `%player%`;
  `OriginalSpeakerName` for lookups: the replacement's own resolution, /dialog names, which find either).
  `TextReveal.Names` tints character names as people (rebuilt when `ModManager.Revision` changes). Portraits
  through `ModMaterials` (Preload from the main menu). Example: frontier_systems' Captain Vega. Verified in Play mode: a
  dialogue page by id, one by key with a rename, a replaced story speaker (mirrored), a radio call in flight.
- **Mod races** (remake, 2026-10-25, the user's request for the ES2 galaxy; called factions until 2026-10-28, renamed
  because the game itself only has races, and the multiplayer factions (`NetFactions`) are something else;
  `Modding.ModRaces`, a mod's `races.json`, an older `factions.json` read the same way): race numbers from
  `ModRaces.FirstRace` (32), numbered by the registry (`ModRegistry.Kind.Race`, "races" in mod_registry.json, the old
  "factions" read; afresh in a session), with a `look` race (0-3, 8, 9) for every table indexed by race (hangar, bar,
  visitors, music, NPC guns, freighter model, jumpgate: `Standing.Look`), an emblem (`ModRaces.Icon`), a standing of their
  own (`Session.ModRaceStanding`, key -> -100..100, saved as `modRaceStanding`, an old save's `factionStanding` read;
  hostile at -71, friend at 71; `hostile` = always an enemy) and relations (`ModRaces.Relation`, `Standing.RacesHostile`:
  unnamed = enemies if either is hostile or the other is pirates / Void / Specters, else neutral). `Standing` handles them
  everywhere the game races go (Toward / IsEnemy / IsFriend / ApplyKill / ApplyDelict / EnemyRaceOf / RaceName /
  RaceWord). systems.json `race` may name one, `"traffic": "mod"` (`ModWorld.ModTrafficOnly`: no game freighters, no
  pirate events), `locals`, `raiders` (`TrafficPlan`; stations.json `orbit.locals` / `orbit.raiders` beat them in that
  orbit, 2026-11-05, EVERSPACE 2's location_spawns: `ModWorld.Locals(system, station)` / `Raiders`, resolved when used
  with the orbit's `owner` mod, also the hangar's parked ships in a mod-only system); ships.json `race` / `traffic.races` (resolved in
  `ModContent.ShipData`: JsonUtility can't read strings into ints; an unknown one is a mod warning, once:
  `ShipDef.refsReported`); a mod race's fighters always fly mods' ships (`ModTraffic.Pick` chance 1,
  `ModCapitalShips.ChanceFor`). Lounge diplomats in a mod race's system (`AgentGenerator.AddModRaceDiplomats`,
  `Agent.modRace` (saved as "faction" before: `FormerlySerializedAs`), `LoungeChat`: restores to 0). The Status window
  lists the non-hostile mod races in the game's reputation look (the race status bar, the emblem with a standing-coloured
  glow, `StatusWindow.RaceEmblem`). The station header, star map, lock plate and HUD use the mod race's name and emblem.
  The lock plate (CombatView, NavigationView) draws it 36x36 like race_N: it took the PNG's own size, so a big emblem
  overflowed and squashed the plate (Discord 2026-11-11).
  Emblems load through `ModRaces.Emblem`, a cache of their own: ModMaterials destroys its textures at every mods revision
  (each Mod Builder reload), which blanked the emblems a race list or the builder's star map still showed; an emblem keeps
  its texture while its file's bytes are unchanged (Discord 2026-11-11).
  campaign.json `raceStanding` { race: value } sets the start (`ModCampaigns.Start`, after the races are numbered);
  `/peace` (`Cheats.MakePeace`) sets the non-hostile ones to 0 too; `/standing` and `standing(race)` (event-graphs.md,
  chat-and-commands.md) change and read them. Multiplayer: each player's own standings
  (`NetModRaceStandings`, multiplayer.md "Standings per player"). Tests `ModRacesTests`.
