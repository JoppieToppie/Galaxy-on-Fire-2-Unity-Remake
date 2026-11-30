# Audit 2026-11-30: Supernova playthrough, recent commits, file splits, CPU performance

Read-only agent audits, plus fixes for the confirmed bugs. Nothing played in the Editor; edit-mode tests 5286/5301 pass
(0 failed). Nothing committed.

## Fixed this session (uncommitted)

| Bug | Fix | Where |
| --- | --- | --- |
| Market buy: held units lost when the order was cancelled or emptied by another buyer while a payment was pending | cancel refuses and the order stays listed while any buy on it is pending | `Net/Multiplayer/NetWorldMarket.cs` |
| Voice chat never retried after a failed sign-in | retry with 5/10/20/40/60 s backoff, warn once | `Net/Multiplayer/NetVoice.cs` |
| Supernova Challenge "Play again" after dying could start round 2 already over | the old orbit's `Update` stops once the end question is asked | `Space/World/ChallengeOrbit.cs` |
| 92 / 94 freighters had 9 999 999 hull, so the fail objectives could never trigger | the original's 0x4299 hull formula (`Level::createStaticObject`) | `SupernovaLevelsEvacuation.cs` |
| 91 soft-lock: docking at the wreck in state 1 after leaving the orbit unloaded the survivors back | the wreck's docking type goes to 0 as soon as the player docks in state 1 (before the 1.5 s first unload) | `SupernovaLevelsEvacuation.cs` |
| Dying in 158 loaded the Damarque autosave (replaying all of 157) | game over at 158 reloads the duel (`MGame::OnTouchBegin`, module 2) | `SpaceLevelWormholes.cs` (`LoadLastSave`), `FlightHudGameOver.cs` |
| Hans unkillable in 154 | normal hull, invulnerable until state 9, as the original | `SupernovaLevelsFinale.cs` |
| Docking fine (bribe) asked at story dockings the original exempts (Katashun 98/100, B'akrram 138, Bak S'ondorr 120, Var Hastra 141, system 27 before 158, Thynome at 110) | `Story.SkipsDockingFine` | `Game/Story.cs`, `StationMenuDockingChecks.cs`, test |
| Valkyrie / Supernova starts with 40 000 credits | credits 0 after the start advance (`startValkyrie` / `startSupernova`) | `Game/Story.cs`, tests |
| 143: docked delivery left the Chromo Plasma waiting, a free one later | the waiting product counts only in space (`Status::missionCompleted` 0x8f) | `Game/Story.cs`, test |
| 89 asteroid field moved in any orbit | only at Naneroh (`Status::inSupernovaOrbit`, 0x6d) | `SupernovaLevels.cs` |
| 145 explosion model not turned like the array | copies the array's rotation (`setMatrix`) | `SupernovaLevelsPlasmaArray.cs` |
| `Database.Load()` (~6 ms + MBs of garbage) per remote shot sound, per kit remote model, per mod traffic / loot drone spawn | `Database.Shared` | `NetShotMirror.cs`, `NetPlayerModel.cs`, `ModTraffic.cs` |

Risks to check in Play mode: the 91 fix relies on the level tick seeing the docking inside the 1.5 s unload delay; the 158
retry keeps missiles spent before death (the original likely does too); the 110 fine exemption is approximated as
"Thynome during 110" (no dock-into-lounge in the remake, `shortcut:` comment).

## File splits (all compile, tests pass)

Settings, Database (types moved to `CustomShipData.cs` / `CustomShipSpecs.cs`), OptionsCatalogPages, FlightModel,
ModWorldNumbering, ModMaterials, NetGame, PauseMenu, NetPlayer, PlayerDevicesEffects, Hangar, Gun, MainMenuMultiplayer:
every resulting file under 60 KB (OptionsCatalogGraphics 57 KB is one method). Not split: `SpaceLevel.cs` (69 KB) and
`FlightHud.cs` (65 KB), mostly Unity messages / one big per-frame method the tool can't move.

## Open Supernova findings (not fixed)

- 105 step 11: the bomb's implosion and fade come 2.5 s late (the remake times from the launch, the original from the
  step start); the bomb isn't moved on in step 12. `SupernovaLevelsBomb.cs:206-218`.
- 105 step 9: revived Specters at x 20000/25000/30000 instead of 10000/15000/20000, y relative instead of absolute (`:187`).
- 105 step 6: cloak fades in (original instant); the player isn't frozen / hidden in the 10 s shot (`:161-162`).
- 125: pirate offset signs (`:311`), end-of-step-3 facing / autopilot / lock reset missing (`:327`), `dock.Undock()` after
  a hack the original doesn't do (`:338`).
- 154 / 157: "line over + N ms" waits count from the state start, not the line's end (cuts 1-3 s early); with a short
  translated line of 3092 and no voice, the 157 big blast could be skipped. `SupernovaLevelsFinale.cs:198-218, 441`.
- Co-op: a late guest replays the 157 blasts and sounds (`SupernovaLevelsCoop.cs:59-123`).
- 139: no re-dock ease-in after the second hack (cosmetic). Collecting sparks needs a collector turret (original: any
  turret in turret mode). `FlightHints.OnPlasma` can play the red plasma radio during a mission.
- 102: Rhinos hidden at the carrier jump are still driven by `ShuttleRoutes`; pads stay taken when a shuttle dies on one.
- 142 accepts any 15 ionizing missiles (original item 197 only). 110 docks in the hangar, not the lounge.
- Imported original saves at 116 / 125: progress bits numbered differently.

## Open findings from the last 40 commits

- `NetWorldHeist.RunHeist`: the delivery check runs before the destroyed check, so a dead carrier that reaches another
  station's hangar first may count as delivered (plausible).
- `TurretAim.YawError`: yaw stalls with the barrel near ±90° pitch (low).

## Performance fixes made (uncommitted; compile clean, edit-mode 5295/5310 pass, nothing profiled or played)

- **Patch weaver**: `PatchTable` has no static constructor; `Table` stays null until the first patch (PatchRuntime
  allocates it), and each prologue starts `ldsfld Table; brfalse` (no mods: one load + one branch, no class-init check).
  Test `TheTableNeedsNoClassInit`. ~20 more hot tiny members marked AggressiveInlining (Hitpoints, Target, CollisionVolume,
  TargetGrid, Obstacle.MayTouch, HullBody.Collides, HullCollision.Takes, NpcShip getters / predicates, PartAnimation
  helpers): mods can no longer patch those.
- **Jobs + Burst** (GoF2.Space now references Unity.Burst / Unity.Mathematics; each keeps a managed path for small counts
  and has an equivalence test): NPC box scans (`NpcScan.cs`, from 8 scanning ships), radar projections
  (`RadarProjection.cs`, from 32 targets), asteroid spin (`Spin.cs`, `IJobParallelForTransform`, from 16 rocks). Not
  jobbed: NPC avoidance (can't be exact without splitting `NpcShip.Update`; transform reads cut instead), part animations
  (key-index hints made them cheap).
- **Multiplayer**: `NetProxy.Spec` / `Aggressors` cached on change; `NetOrbit` uses a live proxy registry instead of
  `FindObjectsByType` each frame; the local `NetPlayer` loadout and the hangar turret refresh rebuild only on equipment
  change (`Hangar.EquipmentWatch`; the build text at 4 Hz).
- **UI**: crosshair, lock ring, lead mark, reticle, touch knob / gauge and lens flare move with `translate` (no layout
  pass); CombatView markers skip unchanged writes; MissileWarningView no longer hides and re-shows every frame; star map
  lookups, speedrun timer text, TextReveal builders cached.
- **Per-object updates**: one driver for camera-facing shots (only when the rig stops updating), asteroid spin, throttle
  glow and explosions skip unchanged writes; PlayerCollision / PlayerTurret / FreeLookCamera / GasCloudField / Mining /
  RocketTrail allocations and repeated native calls removed; NPC `HitTargets` once per frame, `Camera.main` once per
  Update, turret first picks spread over 0.75 s; PartAnimation key hints and write-on-change; Backdrop's camera pass skips
  re-placing when nothing changed.
- **Misc**: `Database.Load()` → `Shared` on saves too; EventRunner per-frame arrays and quest-probe lambdas; mod
  `lateUpdate` skipped when no script handles it; `Database.MountsOf` cached for external docks.

Still open (bigger or policy): physics simulation mode / collision matrix (check mods' `LuaBehaviour` first), AutoLods
mirror-on-change, NPC engine loops paused when inaudible, 30 fps in menus / docked on mobile + Swappy, Volume framework
via scripting on mobile, the per-shot RPCs batched into the pose tick, `TouchControlsFreeFlight` aim pad still left/top.

## CPU performance (phones), ranked across areas (the audit)

Nothing was profiled: confirm the top items with the Profiler on a device before rewriting.

1. **Patch weaver prologue on every method** (`Editor/CodeGen/PatchWeaver.cs`): in IL2CPP it is a class-init check
   (`PatchTable` has a static constructor) + static load + null check + bounds-checked load + branch, and it stops IL2CPP
   inlining every expression-bodied getter (`Target.Alive` has 263 call sites). Fix: no static constructor, `Table` null
   until the first patch (one load + branch), and skip tiny bodies (~16 IL bytes) or mark hot ones AggressiveInlining
   (Hitpoints, Target, FlightModel getters, CollisionVolume, NpcShip.Valid / Race / InBox, Obstacle.MayTouch,
   TargetGrid). Policy call: tiny methods stop being patchable.
2. **Physics simulated for nothing** at 50 Hz: every hull is a kinematic body with MeshColliders, the collision matrix is
   all on, nothing reads the result (queries use `HullCollision.Sync`); max timestep 0.333 lets one hitch run 16 steps.
   Fix: `Physics.simulationMode = Script` (FixedUpdate only while a mod `LuaBehaviour` exists), clear 23/24 in the
   matrix, max step 0.1.
3. **NPC target / wake scans, N²**: `NpcShipTargeting.cs:196` and `UpdateSleep` walk every enemy every frame with ~5
   native calls each (~8k calls/frame at 40 ships). Use the cached `BroadSphere`, run every 150-250 ms staggered. Also
   `NpcShip.HitTargets` rebuilt 3-4x per NPC per frame in sessions; `Camera.main` 3x per NPC; `Steer` / `Avoid` re-read
   the transform ~40 times.
4. **AutoLods.LateUpdate** mirrors ~10-12 renderer properties per LOD renderer per frame (LODs on by default on phones).
   Mirror on change only (`AutoLods.Sync(root)` from cloak / skins / damage / hide).
5. **Radar and HUD markers**: `CombatRadar.InBox` / `Better` project each ship twice with `WorldToScreenPoint` +
   `Screen.width/height` (~4-5 native calls per ship; 4000/frame in fleet battles); reuse CombatView's cached
   view-projection. CombatView makes 10-15 inline style calls per marker per frame even when unchanged: keep last values.
6. **HUD layout every frame**: crosshair, lock ring, lead mark, mouse reticle, touch knob, throttle gauge, missile
   diamonds and the 7 lens-flare images move with `left` / `top` (layout pass each frame); bars resize by width. Use
   `style.translate` / `scale`. `MissileWarningView` is hidden and re-shown every frame during an attack.
7. **PartAnimation off screen**: only gun shots set `onlyWhenSeen`; every station / ship part evaluates its keys (linear
   key search, ~12 per track) and UV tracks write property blocks every frame. Default `onlyWhenSeen` for looping
   decorative parts, cache the key index.
8. **Multiplayer allocations**: `NetProxy.Spec` builds a string of up to 4 KB on every read (~7 reads per proxy per frame,
   ~10-20 MB/s of garbage on a client): cache on change. `NetOrbit.UpdateNpcHooks` does `FindObjectsByType<NetProxy>`
   every frame. The local `NetPlayer.Update` rebuilds the loadout strings every frame (20-30 allocations). Shot hooks,
   `Aggressors`, `ApplySentries`, `NetHangar` strings re-parsed every frame. One reliable RPC per shot.
9. **Per-instance updates**: `CameraFacing` LateUpdate per projectile / impact (hundreds in fleet fights, repeating what
   GunRig did); `Spin` per asteroid (40-80); NPC engine loops all playing at volume 0 (pause inaudible ones, 32 real
   voices on mobile).
10. **Hangar `RefreshTurret(false)` every frame** while docked (lists, HashSet, LINQ, `string.Join`): rebuild on
    equipment change.
11. **Frame rate**: 60 fps in the main menu (a full simulated orbit) and docked on mobile; Swappy off. 30 fps / on-demand
    rendering there, Swappy on.
12. **Smaller**: Mining's idle lock projects every asteroid every frame; `PlayerCollision` repeats 16 OverlapBoxes and
    `GetComponent` 3x; `PlayerTurret.On` allocates per turret per frame; `TurretCore.Blocked` raycasts every host
    collider per aligned turret per frame; `RocketTrail` rebuilds its whole mesh; turret picks all land on one frame
    every 3 s (seed `pickMs`); `StarMapOverlay` `Find` lambdas + double text set + full Painter2D redraw per frame;
    `TextReveal` ~1000 allocations per frame with Animated dialogue; 4 always-on extra `PanelRenderer`s; event quest
    probes allocate a new `EventRun` per quest per second; `FolderStamp` disk scan every 30 s; `SaveGame.cs:326`
    `Database.Load()` per save; Volume framework updating every frame on mobile; Backdrop placement done twice a frame;
    `AssembledObject.Awake` renderer scans on every explosion instantiate.

Already fine: static reflections, no camera stacking, pooled Sfx / shot voices / explosions, CombatView translate +
cached view-projection, text set only on change, NetPoses (20 Hz deltas), Settings values cached, Localization lookups.

## GPU / graphics (phones: tile-based GPUs), ranked across areas — audit only, nothing changed

Nothing was captured on a device; confirm the top items with AGI / Xcode GPU capture first. Items that change the look
(1, 4, 9, 13) need a visual check.

1. **Bloom is never really off**: the pipeline assets' default volume profiles (`Mobile_RPAsset` → `SampleSceneProfile`,
   `PC_RPAsset` → `PC_RPAsset_VolumeProfile`) carry an active Bloom (high-quality filtering), Neutral tonemapping and a
   0.2 vignette that every camera gets; `Bootstrap.ApplyPostProcessing` only switches the scene Volumes. Low (Android's
   default) still runs the full bloom pyramid, and every scene is tonemapped although options.md says it isn't. Remove
   them from the default profiles (decide tonemapping / vignette on purpose).
2. **A discard in every hull variant** (`HullForwardPass.hlsl:715` wreck cut-away, `:751` `clip(-1)` for decals, the
   DepthOnly / DepthNormals passes): a static discard costs Apple HSR, Mali FPK and Adreno LRZ on every ship, station
   and asteroid. Put the cut-away under a `multi_compile_local _GOF2_CUTAWAY` on wreck material copies; disable the
   renderer instead of `clip(-1)`.
3. **Mobile bloom at desktop quality** (`GoF2_VolumeProfile`, `MainMenuVolume`): high-quality filtering (bicubic
   upsample on each mip, each mip a stored pass) and 6 iterations. On mobile: HQ filtering off, Quarter downscale, 4
   iterations.
4. **Space fog sprites always on** (`OrbitBuilder.cs:713`, `SpaceDust`): 15 additive 500 m quads around the camera,
   2-5 full-screen blended layers; the Fog option doesn't touch them. Fewer / smaller / off on Low.
5. **Backdrop quads** (`Backdrop.cs:346-372`): sun, planet, rings and streak as screen-sized-plus alpha / additive quads,
   mostly transparent texels. Tight-fit meshes around each texture's alpha (≈50-80 % less fill).
6. **Cloak / shield copy** (`CloakPass.cs:175`): a full-resolution mid-frame copy while any cloak exists in the orbit,
   even off screen (splits the tile pass). Half-size copy, and skip when no cloaked renderer `isVisible`.
7. **Sky cubemaps / planets / iOS sizes** (memory, bandwidth): sky strips keep 2048 faces on phones (Android override
   likely ineffective, iOS none; `ignoreMipmapLimit`), ~15-33 MB per cube; `GoF2Planets3D` 133 HQ textures without a
   mobile override (~23 MB per planet on iOS); iOS has almost no overrides and runs Texture quality Full by default.
   Cap faces at 1024 on phones, planets 2048 / 1024, iOS Half on ≤4 GB devices.
8. **Additional lights**: headlight spot + bounce + planet directional light per pixel on every hull in range;
   `Mobile_RPAsset` allows 4 per object. Bounce off on Low / Medium, limit 2, the planet light as a Hull uniform.
9. **Hull shader weight**: the sun-gamma path does 9 `pow` per pixel (`HullForwardPass.hlsl:806,814`; Cloak too):
   use the Fast sRGB conversions; wreck noise / livery / decal code compiled into every game-hull variant (keyword it);
   URP environment reflection still sampled (empty on Android) + probe blending / box projection on in Mobile_RPAsset;
   Chorus shell texture reads in every hull's shadow / depth vertex shader (`shader_feature_local_vertex _GOF2_PBR`).
10. **Android display path**: `androidBlitType` Always (an extra native-resolution copy; try Auto, retest #45), Swappy
    off, back buffer always native (1440p phones run FSR 1 + final blit + UI at ~4.5 MP; Fixed DPI ~400), MSAA 8x
    allowed on phones (clamp to 4), SMAA High and the station's TAA on mobile (Low quality, no TAA).
11. **Main camera behind opaque full-screen UI**: the menu orbit at 60 fps with the station's LODs forced off, the hangar
    under the station menus; `ShipPreview` renders a second camera every frame (MSAA, mips on PC). Stop or cap the
    main camera under opaque panels, render the preview only when its angle changes.
12. **Station scene**: the Space Lounge renders realtime soft main-light shadows every frame for a static room (bake
    / characters only); the hangar shadow forces a depth texture for one decal (draw a flat quad at the known floor
    height for the turntable).
13. **UI and memory**: `GoF2Hud` 287 of 291 images RGBA32 (75 over 128 px, 17 MB, gain nothing from the atlas);
    `UI/MainMenu` ~27 MB uncompressed (`logo_fishlabs` 10.9 MB): ASTC 4x4 / BC7 above 64 px (≈50 → 12 MB). Mesh
    Read/Write on 430 of 1127 fbx (66 % of vertices; 52 explosion / wrecked meshes needlessly); 146 copied `*_lod_N`
    meshes still referenced by prefabs (25 % of mesh data); tangents on 572 unlit meshes; no mipmap streaming.
14. **Variants and smaller shader items**: Hull compiles ~4232 variants for ~8 real combinations (strip reflection
    probe, PCSS, irradiance, volumetric fog, light layers…); Enhanced-stars code always compiled into the sky (integer
    `%` / `/`); shield bubble samples its noise even with Remastered fx off; hazard volume runs its procedural shader
    while the camera is outside (mods); PC asset requires depth + opaque textures for every camera (Chorus / ES2 mod
    effects read depth without asking: give them a request first) and runs full-resolution SSAO with no preset to turn
    it off; property blocks left on after HullWarpIn / HullHitFlash end (SRP Batcher).

Already fine: Forward mobile renderer with native render pass, intermediate texture Auto, no depth / opaque copies on
mobile, no space shadows, ASTC, Vulkan pre-transform, linear colour space, SRP Batcher-compatible hand-written shaders,
pooled explosions, icons / portraits rendered once, sensible far planes, sRGB flags right on data maps.

## GPU fixes made (uncommitted; compile clean, edit-mode 5308/5323 pass; nothing captured on a device or played)

- **Post-processing**: Bloom, Tonemapping and Vignette removed from the pipeline assets' default volume profiles (bloom
  Off now really is off; flight and station scenes lose the Neutral tonemapping and the 0.2 vignette — look check; the
  main menu keeps its own). Mobile bloom: no HQ filtering, Quarter downscale, 4 iterations.
- **Pipeline / player settings**: Mobile_RPAsset 2 additional lights per object, reflection-probe blending / box
  projection / atlas off; MSAA clamped to 4 on phones; SMAA Low and no station TAA on mobile; Android Swappy on; PC SSAO
  downsampled. Left: PC depth / opaque textures (mod Chorus / ES2 effects read depth without a request), `androidBlitType`
  and resolution scaling (#45, need a device), StarMap `stopNaN`, the PC asset's probe / light-layer settings.
- **Hull shader**: no discard in game hulls (wreck cut-away under `_GOF2_WRECK` on shared keyworded material copies,
  no-decal faces turn the Hull passes off); fast sRGB on mobile; decals / liveries / Chorus shell reads under `_GOF2_PBR`.
- **Other shaders**: Cloak fast sRGB on mobile; ShieldBubble noise only with Remastered fx; Enhanced stars under
  `_SKY_STARPOINTS` (also on the Khador rift); hazard volume renderer only while the camera is inside; variant
  stripping of PCSS, screen-space irradiance, volumetric fog, quadratic falloff.
- **Fill / lights**: Low builds 6 smaller fog sprites; the cloak copy runs only while a cloaked renderer is visible, half
  size on phones; no headlight bounce on Low / Medium; HullWarpIn / HullHitFlash clear their property blocks.
- **Station / UI**: ShipPreview renders only on change (≤30 Hz spin); lounge additive / alpha parts don't cast, shadows
  none on Low / hard on Medium; the menu station keeps its LODs; the screen fade is display:none at opacity 0.
- **Imports (reimported)**: 443 unlit meshes without tangents; 1,034 texture metas: sky faces 1024 (nebulae) / 2048
  (stars) on Android and iOS, Planets3D 2048 / 1024, iOS caps matching Android, UI images over 64 px compressed,
  metallic maps 1024 on phones, mipmap streaming flags on ~590 world textures; QualitySettings streaming on (Mobile
  256 MB, PC 1024 MB).
- **Copied LODs**: 49 Assembled prefabs point their copied LOD renderers at the LOD 0 mesh (GoF2 > Build > Assembled
  Prefabs: Share LOD 0 Meshes); 143 of the 146 `*_lod_N` fbx are no longer loaded or shipped (deep science's real LODs
  stay). `HullCollision` skips a second collider for the same mesh at the same place.

Check in the game: the scenes without tonemapping / vignette, wrecks breaking up and warp-ins (new keyword), kit decals,
cloak / shield refraction on a phone, Low fog, lounge shadows, ship preview, menu station LOD pop-in, the HUD on Xbox
(BC7 UI), and frame pacing on Android.
