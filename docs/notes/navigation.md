# Navigation

Notes moved from `CLAUDE.md` (its index lists every notes file). Code comments citing `CLAUDE.md "<section>"` mean the section or bullet of that name here.

## Navigation (locks, autopilot, planet jump, fast-forward)

Research: `Reference/research/autopilot_travel.md` (+ `Reference/tools/autopilot/autopilot_tables.py`). `Navigation` (on
the player ship) and `NavigationView` (flight HUD).

- **Locks** (`Radar::draw`): the station and the visible jumpgate (on screen, within +-w/6 of the centre and +-w/16 of
  the crosshair) and the other stations' planets (+-w/32 of the crosshair; the current station's own planet never).
  Scanner lock time (attr 29, 8000 ms without), no -200 ms and no ring delay (unlike asteroids). Landmarks beat planets,
  planets beat asteroids (`Mining` asks `BlocksAsteroidLock`). HUD: bracket + name + "Tech level" + distance
  (`Radar::calcDistance`, the original's own "m/km") near the centre, jumpgate icon elsewhere (off screen on the radar
  ellipse), planet names only while in the lock box, top plate with the system's race icon.
  Distance checked against iOS 1.1.19 `Radar::calcDistance` 0x100114c98 (2026-11-09): from the camera (`Radar::draw`
  copies the camera matrix's translation to +0x2cc), half the per-axis differences truncated, `8 * (int)(sqrt(sum) / 64)`
  "m" (units / 16), "x.ykm" from 1000 m: what `Navigation.FormatDistance` does with the camera (0.05 m a unit in Unity).
- **Crosshair on the autopilot** (`PlayerEgo::draw` 0xae4d0, #85): not drawn while the autopilot flies (+0x158), outside the turret
  view; the remake makes it transparent (`.crosshair--autopilot`) so the throttle gauge and lock rings keep its place.
- **Menu presses** (remake, #85): `Navigation.PressesBlocked`, true while a menu, conversation or map halts the controls and for
  the frame after it closes: the boost, level out, brake override, dodge, gyro recenter and the secondary switch ignore their
  presses then (A on the pause menu's Resume, an autopilot or quick menu entry boosted the ship).
- **Autopilot** (station / jumpgate locked + action): "Target: X" + sound 28; `ShipController.autopilotTarget` steers by
  `moveToPosition` (world up; the model banks into the turn by its return value: the signed turn per frame averaged over
  5 samples × H·750/63·1.2 × 15.14, clamped, eased by dt·H/81 into the yaw rate, `FlightModel.AutopilotBank`, taken per
  original frame (`OriginalFrame.Ms`, 16.7 ms) of real time: the frame rate doesn't change it, but fast-forward does, as in the original (its update runs
  with dt x 5, so each sample carries five times the turn and the ship banks hard, to the limit 1.2 x a full stick's; a
  player's report with the original's video: the remake divided it away by the scaled dt); #45: it flew the turns flat;
  the rate is also the yaw rate +0x27c, which the model banks from, so handed back the ship eases out of the turn),
  throttle reset to 100 % once, stick ignored, throttle / boost / guns still work. Within 16000 units of the station it
  docks by itself. Action again (or the touch autopilot button) = "Autopilot Off" + sound 29. Reaching the gate opens
  the jumpgate flow (see "Star map and system travel"; with a destination set it jumps on unasked by default, the option
  "Autopilot takes jumpgates", star-map.md "Jumpgate").
- **Programmed destination** (`Session.ProgrammedStation`, from the star map;
  `LevelScript::setAutoPilotToProgrammedStation`): at the end of the launch / arrival camera the autopilot flies to its
  planet in this system (the planet lock then jumps by itself), or in another system to the gate (gate orbit) or the
  gate station's planet. Arriving at the destination's orbit clears it. Remake: a destination past the gate neighbours
  is flown to gate by gate, each later gate jumping on unasked (star-map.md "Jumpgate route planning").
- **Planet jump** (planet locked + action, no confirmation): sound 5, the camera freezes and looks at the ship, straight
  on at 8 u/ms for 3 s, HUD hidden, then `Space` reloads in that station's orbit (`Session.StationIndex`,
  `PreviousStationIndex`, `ArrivedByTravel`): arrival at 4x the previous station's planet billboard (~4 km), or the
  hidden gate in the gate orbit, facing the station, with the travel fly-in camera.
- **Seamless planet travel** (remake, experimental, 2026-12-12, the user's; Options > Cosmetics > Presentation "Seamless planet
  travel", `Settings.SeamlessPlanetJump`, on in both Fast and Fancy and so by default, a presentation option each player
  sets for themselves; there since a contributor's review of PR #423): the planet jump as one flight into the next orbit, no load and no
  arrival camera, at most 8 s (`Data.HyperJumpTimeline`, its clock; `HyperJumpTimelineTests`). `Navigation.StartJump`
  takes it after the Khador Slipstream's planet run (a rule of the save's, which a presentation option doesn't override)
  when `HyperJumpPossible`: not in an arena, not between the systems, not from the alien
  orbit, not into a `ScriptedArrival` orbit (story level, freelance mission, event quest), not in VR, the warp shader
  supported. `NavigationHyperJump` holds the ship (`Jumping` while leaving: the HUD's cinematic look, invulnerable, no
  collisions; `HyperArriving` while arriving: the same hold with the HUD and radar back); `World.HyperJump` flies it:
  - Settling first (the user, 2026-12-13: a jump started while boosting dropped to the ship's own speed at once with the
    drive's boost look on): when the ship isn't at its own steady speed (`ShipUnsettled`: a boost or its look, Chorus
    flight's travel boost, the fast-forward cruise or the cruise drive, a heavy hull running down) `BeginHyperJump` holds
    the jump (`HyperSettling`, the menus closed, the guns off, the player's input locked): the boost winds down through its
    own closing sixth (`FlightModel.WindDownBoost`: the look eases out from what it shows, then the speed and the recharge
    as when it runs out; free flight's held boost lets go with the input), the cruise drive stops (`DriveBlock`), the
    autopilot brings the nose onto the planet (a point 14 km along the way to it), and once it flies steady and within
    1.5 deg for 0.3 s (5 s at most) the jump starts. The jump's speed is the one the ship really flies at
    (`ShipController.SpeedMetersPerSecond`, free flight's too), not the model's.
  - 0-1.6 s spool: the ship computer's "Activating hyperdrive." (`RADIO_0_12`, text 1686; a sound object that outlives
    the swap; off by default, Options > Sound > Effects "Seamless travel: hyperdrive voice", `Settings.SeamlessJumpVoice`), a cloak coming off through its own closing fade
    (`PlayerCloak.Disengage` -> `Cloak.WindDown`: from what it shows into the last 2 s of its time, the hull dissolving back
    in, then its cooldown as ever; its sound as the fade starts, not after the voice at its end; the user, 2026-12-13: it
    had popped off at once, then its sound came only after "Activating hyperdrive."; a charge just ends; no cloaking
    during the jump; over long before the swap), a boost's sound still playing fading out
    (`PlayerEngine.FadeOutBoostSound`, 0.6 s, also as the settling starts: the original's one-shot ran on into the jump),
    the ship turns onto the
    planet as this orbit draws it; the next orbit read a piece a frame while the ship is still slow (`Prepare`, 60-560 ms:
    `SpaceLevel.PrepareArrival` / `Prepared`, `OrbitLayout.Build` and the arrival, `OrbitBuilder.MakeSky` into the sky's
    blend layers, its own `Backdrop`, the lights, `OrbitBuilder.WarmOrbitModels`); its ships planned then, at the arrival
    point as an arrival by travel (`TrafficPlan.Build`, as `SystemApproach.PlanShips`), their models loaded one a frame on
    the way (`WarmShip`) and the plan handed to that orbit's traffic (`Traffic.CarryPlan`).
  - The hand-over of the planet (the user, 2026-12-12: the next orbit's planet came in much smaller than the one flown at,
    rings unlike): the next orbit's own planet takes the place of the planet flown at in one frame, nothing changing on the
    screen (`PreparePlanets`, `HyperJumpHandOverTests`). The next orbit is turned so its planet stands exactly where this
    orbit draws the other, with its quad's turn (`back` = the target's quad rotation x the inverse of the own planet's;
    the arrival heading turned with it, `HyperJump.ArrivalFacing` into `SpaceLevel.SpawnPlayer`); its size is the drawn
    one (`Backdrop.PlanetLook`: scale x planetSize; the orbit planet's zoom, getPlanetScaleFactor's +-0.2 by the camera's
    z, held at the stop's for the whole way, `Backdrop.orbitZ`, so only the growth changes it; the size had come out up to
    three times too small from the zoom of the far start); lit on the side it was seen lit (`HyperJump.HandOverTurn`: the
    pngs have their lit rim on the right, and the two orbits' layouts mirror some planets the other way, their suns on the
    other side; the next orbit is laid on half round the way to the planet then, the ship arriving rolled to suit; the
    planet keeps its own png mirroring and the orbit its sun, so the png shows upside down against the one left (its
    features, a ring's tilt) from the hand-over on; the user, 2026-12-13, screenshots: the lit side had flipped at the swap,
    a cross-fade to its own and carrying the look left over were tried and dropped), tinted as here, its own tint by the
    swap; the png upside down against the one left there, so the planet as the orbit left drew it is drawn over it
    (`Backdrop.AddOrbitPlanetStandIn`: a copy of the body, its companions and ring, turned half round and mirrored as
    there, one sorting order up) and cross-fades to it 0.7-0.15 s before the swap under the warp's peak (the planet
    under it hidden till then, its ring and companions with it: they reach past the stand-in's disc, and the two rings
    showed crossed, the user's screenshot; under it 1 - a^2 of the stand-in's a) (the user, 2026-12-13: it
    turned upside down at once at the hand-over; a fade the user's pick over keeping the look left); a ring planet's
    ring comes along as the same
    billboard (`AddOrbitPlanetRing`: the orbit itself shows the ring sky), handing over to the ring sky (`SkyLayers.SpawnRing`
    / `ShowRing`, turned the same way) under the warp's peak; a ring orbit left fades its ring sky with its planets. The
    texture of the next orbit (`planet_XXX_big` for `_small`) has its disc at the same share and centre (measured: radius
    0.42-0.45 of the png, centre within 1 %).
  - 1.6-3.8 s acceleration: the speed climbs as the cube of the time to 1200 u/ms, sound 5 as the rush. The rest of the next
    orbit's planets and its sun fade in (`HyperJumpTimeline.HandOver`); the planet flown at grows as a real one would, its
    size against the way left to the stop (`PlanetSize` = 1 / (1 + left / `GrowthUnits`), calibrated so it starts at the
    size drawn at the hand-over, to its own at the stop); this orbit's planets shrink behind (`LeaveSize`); its lights,
    sun and sky turn to the next one's (`_SkyBlend` / `_BlendRotation`, as `PlanetApproach`, which is switched off
    meanwhile). From the end of the spool this orbit's scenery the camera can't see (behind it, or under ~1.5 mrad across)
    is switched off a few a frame (2 ms at most); past 480 000 units from the start (30 km on the HUD) its NPC ships too,
    `Traffic` stopped. At 3.8 s `Navigation.LeaveForHyperArrival` (departStation as `UpdateJump`) and
    `SpaceLevel.SwapScene`, the additive swap of the warp arrivals (`HyperJump.Carrying` carries the clock, the warp's
    phase, the growth and the camera's pose to the ship). No flash: the screen goes on unchanged (the user, 2026-12-12).
  - The music plays on (the user, 2026-12-12: it restarted, and with pirates in both orbits too, and hitched at the swap):
    `Traffic.CarryMusic` takes the playing `AudioSource` itself out of the orbit (its own "Music" child, kept through the
    load) with its category, and the next orbit's traffic takes that source over in `Setup` (`AdoptCarriedMusic`): no copy,
    no seek. While the ship arrives the category holds (`HyperJump.HoldsMusic` in `UpdateMusic`: the orbit's ships still
    out of the radar's count would have switched a battle track to the calm one and back, from its start); after the stop
    the music's own rule goes on from the carried category.
  - The swap's frame (measured in the Editor, 2026-12-12: ~140 ms and a ~100 ms frame after it, now ~95 ms and frames of
    ~20 ms): the scene build is one frame (the old orbit's tear-down ~45 ms, spread over its components, the player's
    and the EventSystem's most; the rest of Awake); the arrival's ships come one a frame from the next on (`Traffic.Setup`
    `spread`, from the carried plan, their models loaded). The jump's own clock takes a frame's time but at most twice the
    recent frames' (34 ms at least, `HyperJump.Step`), so the long frame freezes the picture but doesn't throw the ship
    ahead after it.
  - 3.8-7.8 s deceleration: `SpaceLevel` (`hyperArrival`: no launch camera; the arrival point is
    `OrbitLayout.PlanetArrivalPose`, before the station facing the planet flown at, not `ArrivalPose`, which had the
    planet beside the ship at the end) adds the arrival half at the end of Awake, after `TrafficPlan` placed the orbit's
    ships about the arrival point; the ship starts `HyperJumpTimeline.Remaining` short of it (~75 km on the HUD) on the
    line to the planet and slows as the cube of the time left, the station coming up ahead and the planet growing on to
    its own size (`Backdrop.planetSize`). NPC ships farther than 30 km stay off the radar (`NpcShip.RadarHidden` ->
    `HyperJump.HiddenOnArrival`); the HUD comes back from 0.7 s after the swap (`SpaceLevel.HudShown`). At the stop the
    controls and the chase camera (`CarryView` from the ridden pose).
  - Multiplayer (the user, 2026-12-13: "the point is that it works in multiplayer"; single player only before): the orbit
    left goes as with a plain jump's load (`SpaceLevel.SwapScene`'s additive swap; the session's objects live in
    DontDestroyOnLoad, `NetPlayer.FindLevel` takes the new level on `sceneLoaded`, its orbit id from it). 30 km out its
    ships fly on (`ClearOrbit` stops only single player's): the orbit's runner shows them to the others there (NetProxy)
    until the swap, then the server hands them on (`NetState.HandOver`); this game's radar and HUD drop every ship of it
    (`HyperJump.HiddenOnArrival` while `leftBehind`, NPCs and `Target.NetShips`, the proxies and players), and on arrival
    shows only those within 30 km. The next orbit's traffic is built only by its first player (`NetAuthority`; the
    carried `TrafficPlan` only then, a follower's traffic is passive), its asteroids the session's seeded field
    (`SpawnNetworkAsteroids`). Players jumping to the planet together stop 80 m apart by client id, as the launch's
    slots; answering a distress call stops beside the caller (`NetDistress.ArrivalNear`) still facing the planet (the
    arrival's rotation carried, nothing on the screen turns). The others see the ship speed off (up to 1200 u/ms, 60 km
    from the start at most, within `NetGuard.MaxCoordinate`) and, in the next orbit, come in from ~75 km and stop. Tested
    in a hosted session (`SeamlessPlanetJumpTests.AJumpInASession...`); not with two games yet.
  The camera rides with the ship (its pose at the start, chase camera off), pushed back while accelerating and thrown
  forward while braking, field of view up to +32 deg, a shake with the warp. The look crests at the swap (the user,
  2026-12-13: the stretched picture snapped back to normal there, the push jumping from 7 m back to 5.5 m ahead and the
  warp and the view's width turning from rising to falling at once): each curve levels off into the swap and leaves it
  slowly (`HyperJumpTimeline.Rise` / `Release`), the push eases out of the press and into the throw through the braking,
  its eased value carried over the swap (`TheLookCrestsAtTheSwapWithoutAJolt`). The warp is its own look, not the Khador
  Slipstream's (`Visuals.HyperWarpPass`, `Resources/GoF2PostFx/HyperWarp.shader`, a render-graph pass after the
  post-processing like the boost blur, queued only while a jump runs): a lens stretching the edges, rings of distortion
  running outward, a twist, streaks and a colour split along the rays, lines of light, a dark blue tunnel edge; the
  middle, where the planet flown at grows, bent least. A running time extender is cancelled at the start (its slow-down would
  stretch the 8 s).
- **Planet run** (remake, `NavigationPlanetRun`, `World.PlanetApproach`, 2026-11-01, the user's): a cruise to another station's
  planet loads that orbit in ahead of the ship as a flight into a system does (`SystemApproach`). By hand: the cruise button
  held with the nose within 8 deg of a planet (a locked one only when it is that close too), any cruise drive (35 deg off the
  course or the drive's end stops it, and the orbit fades back out). In place of the planet jump: with a drive that flies between the systems mounted, the action on a locked
  planet or the autopilot reaching one starts the run instead of the scene, the autopilot flying it and holding the drive;
  where the drive can't run (hostiles) or stops on the way, the original jump goes (`JumpsBlocked` and `PlanetJumpRefused`
  asked again first). Both on the planet jump's terms, the user's rule: no charge and no energy cells (`CruiseDrive.Engage`,
  `RunFree`; by hand only within 15 deg of the course, so a planet ahead is no free cruise to elsewhere). A run keeps the
  programmed destination as the planet jump does (`SystemJump.LeaveInterstellar`'s `hopping`), and ends instead of leaving
  while `SystemJump` charges or runs a jump (`Navigation.TravelBusy`). Backdrop planets stay with the camera, so a run
  flies at a point `RunApproachUnits` (14 km; `ApproachUnits` 20 km until the user's 2026-11-01 "quicker") along the way to
  the planet, fixed at its start, and leaves at `ArriveUnits` (8 km): 6 km of cruise. `Session.WarpLocal`:
  the arrival is `OrbitLayout.PlanetArrivalPose`, facing the orbit's planet (unlike a system's), the plain warp with no web, and
  the orbit's planet starts at the size it had here. This orbit's planets and sun hand over to the next's in the first
  eighth of the blend (`SystemApproach.HandOverBy`, 0.125; they went only near the arrival, the user, 2026-11-01).
  Never into an orbit a script sets up on arrival (`Navigation.ScriptedArrival`: a story mission's level, a freelance
  mission's target, an event quest's; the user, 2026-11-01): its opening (a placed start, an ambush, a cutscene) is written
  for the planet jump, not a warp's held fire and carried speed, so the jump on its planet is the plain one and a cruise
  aimed at it no run; an arrival from between the systems loads such an orbit as after a jump (`SystemJump.LeaveInterstellar`).
  Single player only. No encounters roll during one.
- **Autopilot menu** (`Hud::initHudMenu(3)`): the touch autopilot button, Q or the controller's View button while
  nothing else flies the ship (1-8 pick an entry; with keys and mouse the entries read "1." to "8.", like the PC
  version's numbered menus; remake: Q / E / V / K do nothing during a level's cutscene, #46); the game pauses
  (`Time.timeScale` 0). Entries: "Destination: X" (programmed station), Asteroid field (the field centre; like the
  original the autopilot keeps flying there until switched off), "<name> Station", Jumpgate (gate orbit only). Pick =
  "Target: X" + sound 28 + autopilot.
- **Quick menu** (`Hud::initHudMenu(0)`, "Menu" 172): the touch quick menu button, E (the PC version's "Actions") or the
  controller's D-pad left; refused only while mining, so it opens on the autopilot too (`MGame::OnTouchEnd` key 4).
  Entries in its order: 266 **Secondary weapons** with any secondary mounted (its list `initHudMenu(1)`: "<name>
  (<amount>)", a pick selects it), 306 Wingmen, the cloak (the item's name), 1359 Khador Drive, and (remake) the time
  extender (the item's name; half-transparent while recharging), so one key reaches every device. V / K open Wingmen /
  Khador Drive directly.
- **Fast-forward** (hold the touch button, Tab, or controller Y) while the autopilot, an asteroid approach or an object
  docking's approach runs, the target is >= 20000 units (1 km) away and no hostile ship is around. Single-player autopilot can ignore
  nearby hostiles with "Time speedup near hostiles" enabled in Time speedup mode. Fast-forward sets `Time.timeScale` to 5
  for the whole game; stops on release, arrival or when the autopilot ends. Multiplayer (remake): the shared world can't
  run 5x for one player, so the held button is a **cruise mode** under the same rules (`Navigation.Cruise`,
  `CruiseFactor`): only the player's forward movement up to x5 (`ShipController`'s step, `Mining`'s approach; turns,
  timers and the camera at their own pace), eased in over 3 s (smoothstep) and out over 1.2 s (`CruiseFactor`), the HUD
  hint "CRUISE" (Extra `hudCruise`); it looks and sounds like a boost (`FlightModel.CruiseVisual`, eased over 400 ms, in
  `BoostVisualPercent`: the FOV, exhaust, engine glows and mod flames, the other players' copies; `LooksBoosting`: the
  camera / controller rumble, the boost sound's start and stop; without a booster item 71's boost sound,
  `PlayerEngine.cruiseClip`: a new pilot's Betty has none), while `IsBoosting` (missile evasion, the recharge, volatile
  goods) stays the real boost's.
  **To a stationary lock** (remake, 2026-11-02, the user's; `Navigation.LockFastForward`): in manual flight too, under the
  same rules (>= 20000 units from it, no hostiles, not the time extender), with a stationary object locked
  (`StillLockUnits`): the station, the jumpgate or a waypoint, or a docking target, the locked asteroid (`Mining.Locked`)
  or the locked ship (`CombatRadar` publishes `Navigation.ShipLocked`) once it has moved under 0.01 units / ms for 500 ms
  (`Core/StillLock`, so a proxy's jitter passes and a ship on its way doesn't). Not a planet (the backdrop's, never reached:
  its lock jumps), nor with a cruise drive fitted (the button stays the drive's), mining, docking or a planet run. The
  touch button shows (`NavigationView`) and the hint row gains "FAST FORWARD (HOLD)" / "CRUISE (HOLD)" (`FlightHud`'s
  `lastLockFastForward`). No heading check: away from it the distance rule alone holds.
- **Cruise drive** (remake, `Flight.CruiseDrive` rules + `NavigationCruiseDrive`; a mod item based on the Khador Drive
  with `cruiseSpeed` 133 > 0, `Shop.IsCruiseDrive`, its own one-per-ship kind `Shop.KindOf` = `CruiseDrive.Kind`, but one
  drive a ship (the user, 2026-11-03): mounting it over a Khador Drive or another cruise drive is the hangar's swap (287,
  `Shop.Replaces` / `IsDrive`), and so is a Khador Drive over it; a ship that carried both before keeps them; the ES2
  importer's `drives` part, Modding/README.md "Cruise drives"): the fast-forward
  button in manual flight (the original fast-forward keeps it on the autopilot and the approaches). A fresh press held for
  attr 37 ms charges (the Khador bar, Extra `hudCruiseDriveCharging`), then one leg's energy cells (attr 38, x2 Extreme, 0
  with free jumps; `GalaxyMap.RemoveCells`, "-1t Energy Cells", 583 + the cells when short) and the forward speed x attr
  133 / 100 joins `CruiseFactor` (its own ramp 800 / 1200 ms, `Cruising` and the boost look follow it); every attr 134
  units pay a leg. Drops (a HUD line with the item's name, Extra `cruiseDrive*`): release, hostiles (`HostilesPresent`), the
  autopilot / jump / time extender / mining / docking / a halt, a hull the player is pushed out of (`HullBody.obstacle`:
  stations, freighters, objects; `HullCollision.Sweep` along the nose, and their collision volumes by `Obstacle.RayDistance`
  where the hull takes no part under the ship-collision setting, 2026-10-31) within `StopUnits` 8000 (the speed eased down from
  `SlowUnits` 40000), a live asteroid's cube (the ship collision's, grown by `CruiseDrive.SweepRadius`; asteroids have no
  hull, so `CruiseDrive.CubeAhead`'s slab test along the nose finds them, 2026-10-31) the same way, the locked landmark within
  `ArriveUnits` 20000, a hit (`PlayerHealth.Hit`). Touch: the drive takes the fast-forward slot while usable (the clock keeps it while
  the extender runs); hint "CRUISE (HOLD)" (Extra `hudCruiseDrive`). Modelled on No Man's Sky's pulse travel and
  EVERSPACE 2's cruise mode (behaviour only).
  **Encounters** (`Flight.CruiseEncounters` rules, `Modding.ModEncounters` the table with the mods' encounters.json,
  `World.CruiseEncounterSpawner` the spawns, `SpaceLevel` gates them: `EncountersAllowed` = the orbit's own traffic
  (`!ownPassive`, not a multiplayer orbit another player runs, not the prologue) and `CruiseEncounterRules.Allowed` (not
  the alien orbit, stations 10 / 100-104 / 108, systems 25 / 27 / 32 / 33, a mods-only system)): after `MinCruiseMs` 6000
  of a cruise a roll every `CheckIntervalMs` 5000 at `ChancePercent` 10, `CooldownMs` 90000 between two, `MaxPerOrbit` 2;
  the pick by weight among the entries whose rank / security / free-play conditions hold (`CanHappen`). An ambush spawns
  `AmbushAheadUnits` 22000 ahead and drops the drive (`Stop.Encounter`, Extra `cruiseDriveEncounter`; a flyby doesn't); a
  visible entry is a signal: a `Kind.Waypoint` target (the white freelance icon, lockable, the autopilot flies to it)
  `SignalAheadUnits` 45000 ahead and up to `SignalSideUnits` 25000 aside, "Signal detected: X" (Extra
  `cruiseSignalFound`), spawned when the ship comes within `SignalReachUnits` 12000, gone after `SignalLifeMs` 180 s or
  `SignalLostUnits` 200000 away ("Signal lost"); a "quest" entry starts its quest graph (`GameHooks.StartQuest` ->
  `EventRunner.StartQuest`, single player). Built-ins: pirates 2 + rank / 6 raiders (2..5, hostile), trader a freighter of
  the system's race (`NpcTables.RandomFreighter`) + 2 locals, derelict 2-4 junk crates with a freighter's loot roll (empty:
  energy cells), distress a local under attack by 1 + rank / 8 raiders, flyby 3 locals of a random race; names Extra
  `encounter*`. Modelled on No Man's Sky's pulse encounters and EVERSPACE 2's signals (behaviour only).
  Remake 2026-11-03: six more kinds for mods' entries (not in the game's table, whose weights still add to 100), after
  EVERSPACE 2's encounters (decompiled BP_Encounter_FactionBattle (a battle task, GivesCreditsReward / GiveRenown),
  _Trap (SpawnFactorNPCs 1.25, ChanceForTwoGroups 0.2, the second group 650 m ahead in a 20 deg cone), _HiddenStash (an
  invisible container of spawn group 75 found by a detect-signal task), _ResourceDepot (SpawnFactorNPCs 1.5, Resources 3,
  Containers 2), _HighRiskArea (waves, respawns, boss loot, bFailIfPlayerLeaves), BP_EncounterBase's
  CalculateRewardCredits): `battle`, `trap` (named as an unknown signal), `stash`, `depot`, `highrisk`, `lootdrone` (a
  mod's loot drone, `ModTraffic.PickLootDrone`, else a pirate fighter with `SpawnSpec.role` "lootDrone"; neutral as a pirate
  (`alwaysNeutral`), after ES2's Freelancer drone that never turns hostile; see the drone roles in npcs-and-combat.md)
  (`CruiseEncounterSpawner`; `EncounterWatch` pays `BattlePay` when the battle's raiders are gone: ES2's own UMissionLib::CalculateRewardCredits, (800 + 4200 x level / MaxPlayerLevel 30) x RewardCreditsFactor 1, down to 50, the level the orbit's `level` (stations.json: an ES2 location's own, the importer's) or else the station's tech level x 3 (`Es2Level`); the high-risk area the same, runs the
  high-risk area's three waves and its crate of 8-14 loot rolls, ES2's HighRiskAreaBoss drops in its loot_types.CSV,
  `EncounterWatch.BossRolls*`, and stops unpaid past 15 km). Counts are the remake's picks (ES2 places its groups by
  spawn_groups.CSV at the location's level). The ES2 importer's mod writes them (encounters.json). Not done: ES2's
  Scavenger Baiting, Incursion and Rift (Leviathan encounters are left out on purpose).
  `minesweeper` (2026-11-06, ES2's BP_Encounter_Minesweeper with BP_Job_MineSweeper_Task_01's StuckFreighterVariant): a
  freighter of the system's race (`stationary`, group Special) inside one BP_Minefield_BiggerRadius (`MinesweeperRadius`:
  30 000 cm x 0.2 x 3.6) of "ships" kinetic `OrbitMine`s (default 40, MaxMineAmount), marked on the radar, kept
  `MinesweeperClearM` from the hull; `World.MinesweeperWatch` pays `BattlePay` when every mine is gone (shot or set off),
  "Minefield cleared"; the freighter destroyed fails it; past `EncounterWatch.LeaveM` it lapses. The importer's entry: weight
  5, rank 4+, security 0-1 (mines add danger). Tests `AMinesweepersFieldKeepsItsMinesApart`. Not tried in game.
  `challenge` (2026-11-06, ES2's BP_Encounter_ShootingChallenge / BP_Job_ShootingChallenge_Task_01): a Challenger (a local
  fighter of the system's race named so, `SpawnSpec.gunItem` / `gunFactor` `ChallengerDamageFactor` 3:
  ChallengerDealDamageFactor) and NumGroups 4-5 groups of 1 + rank / 12 (at most 2) raiders round the place ("ships" in
  all); `World.ChallengeWatch` scores each raider's death by `Target.killedByNpc` (an NPC's kill is the challenger's), the
  score on the HUD; all gone, `Outcome`: more for the player pays half a `BattlePay` (ES2 gives XP only: GoF2 has none),
  fewer loses, a tie brings one more raider (AdditionalEnemy); leaving past `LeaveM` abandons it (bFailIfPlayerLeaves).
  The importer's entry: weight 5, security 0-2. Test `TheShootingChallengeGoesToTheBetterShot`. Not tried in game.
  `needy` (2026-11-06, ES2's BP_Encounter_ItemsNeeded "Ship In Need" / BP_Job_ItemsNeeded_Task_01): a freighter or fighter
  of the system's race (half each: ES2's freelancer or its freighter; `stationary`, group Special) at 10-40 % hull, no
  shield, needing "ships" (default `ShipInNeed.Need` 3) units of a repair good (ES2's ValidHealItems, here
  `ShipInNeed.Items`: Nanotech 121, Medical Supplies 98; `Pick`: one the pilot carries enough of, else some of, else
  either). `World.ShipInNeed`: within `NoticeM` 2 km its request on the HUD; in reach ahead with enough aboard the action
  prompt "HELP" (FlightHud's chain after the carry puzzle) hands it over (`Shop.RemoveFromCargo`), the hull repairs at
  `RepairPerS` 75 (EnqueueHullRepair) and `BattlePay` is paid (GivesCreditsReward); the ship lost or the pilot past
  `LeaveM` ends it. The importer's entry: weight 6, any security (no danger). Test `AShipInNeedAsksForWhatThePilotCarries`.
  Not tried in game.
  Encounter music (2026-11-06, ES2's DA_MusicSet_Rift_001 / _HighRiskSector_001 / _Dreadnought): an entry's `music` (a mod
  track; a rift entry's sets the rift's, the first mod's) starts `World.EncounterMusic` at the spawn; while it runs
  (`Current`) the orbit's battle music (TrafficSpecials) plays that track instead of the system's `battleMusic` / the
  game's; it ends past `EncounterWatch.LeaveM` or after `CalmS` 15 s without hostiles once `GraceS` 20 s have passed
  (`StillOn`), a newer encounter's replacing it. The importer writes es2_rift, es2_highrisk (and the Dreadnought raid's
  es2_dreadnought, its mission's music step) from those sets' 3Battle layers. Tests `AnEncountersMusicLastsWhileItsFightDoes`,
  `ModEncountersTests.AnEncounterMayHaveItsOwnMusic`. Not heard in game.
  The `stash` and `depot` crates stay until emptied (`Crate.keep`), not the crates' 60 s.
  **Between the systems** (2026-11-03, the user: "encounters should pull you out either in their own space or the nearest
  system"; `CruiseEncounters.Between`): the same table rolls on an interstellar leg (single player, as that space is), the
  security the system left's, but not on the way out, on a dive into the Void, or while a system's orbit is built ahead
  (`Navigation.ApproachRuns`, set by `InterstellarField`). Every entry pulls the ship out, the drive dropped and the
  autopilot off ("X disengaged: Pirates"): **deep space** (`InSpace`): `OutOfSlipstream`, the warp eases out over
  `PullOutMs` 2500 (`WarpSky.Strength`; `SpaceLevel.WarpHolds` holds fire and damage until it ends, and the drive is blocked),
  then the encounter is there `AmbushAheadUnits` ahead; the warp comes back with the drive's ramp and the flag clears at
  full cruise. **Nearest system** (`AtSystem`): "Pulled out of the slipstream at X" (Extra `interstellarPulledOut`), the
  fall-out's way in (`Leave`), the entry carried in `Session.CarriedEncounter` and met ahead once the arrival's warp has
  ended (`ArrivalHeld`), counted as that orbit's (`Came`: its cooldown); dropped if that orbit rolls none. Only to a system
  `CruiseEncounterRules` allows, with no scripted arrival (`ScriptedArrival`) or story refusal (`PlanetJumpRefused`).
  An entry's `interstellar`: pirates, derelict and flyby `space`, trader and distress either (50 / 50, deep space when the
  system won't have it), a quest always the system (its graph needs an orbit), `never` keeps it out.
- **Wreck fields** (remake 2026-11-03, for mods; stations.json `orbit.wrecks` -> `ModWorld.OrbitSpec.wreckCount /
  wreckCentre / wreckSpread`, `World.WreckField.Spawn` with the gas clouds in `SpaceLevelWormholes`): after EVERSPACE 2's wreck
  field locations (Wreck Field, Ghost Fleet, Warship Remains: war wrecks among loot containers), each visit lays out
  `count` (1-60, default 12) wreck containers (the junk crate look) at random in the field's cube (`spread`, default
  60000; a third as tall), each a freighter's loot roll or 1-5 Space Waste (item 99), kept until emptied (`Crate.keep`). Not
  in the alien orbit or interstellar space. Wreck hulls (2026-11-05, `models` / `materials` / `hulks` / `size` ->
  `wreckModels` ...; `WreckField.SpawnHulks`): `hulks` (default 2 x the models, at most 8) of the mod's glTF models among
  the containers, the largest model `size` game units at its largest side (default 8000) and the others in proportion
  as authored (x0.85-1.15; `ModCrates.ExtentOf(key)`), turned at random, placed by a
  `System.Random` seeded by the station (the same for every player), each an `Obstacle` with one box of its bounds
  (`ModCrates.LocalBounds`, `rotates`: turned with it); loaded with the mod crates (`ModWorld.ContainerModels`), none
  placed before they are (`ModCrates.Ready`). The ES2 importer gives its wreck-field locations one, with ES2's wreck
  meshes; its outlaw strongholds are pirate-held orbits (`pirateHeld`: outposts and guards).
- **Rifts** (remake 2026-11-04, for mods; encounter kind `rift`, `Flight.RiftRun` plain + `World.RiftEncounter`; the HUD's
  transfer counter line shows `RiftEncounter.HudLine`): after EVERSPACE 2's Ancient Rifts, read in its code (decompiled
  BP_Encounter_Rift and UGameplayLib::GetRandomRiftMutatorForNextStage, mutators.csv's LootQualityBonus / bAllowedInHighRiskAreas /
  bAllowedInRifts / bAllowedOnlyForRiftBosses, attributes.CSV's mutator names and texts, the values on its Signal Decoder
  items): stages (ships, default 4; the last the boss's) in the orbit where the signal was (ES2 jumps through portals into
  new locations: here the stage's survivors vanish); a fight stage's target GetTargetKillPointCount 15, 21, 26, 30, 35, 35,
  40, 40, 45, 45 + 0..5, MinEnemiesAlive trunc(x 0.4) raiders kept alive (a fifth strong fighters), kill points by
  EPawnType (drone 0.5, fighter 1, cruiser 1.5, capital 2), resolve +0.10 / 0.12 / 0.15 / 0.20 a kill, drained 0.016/s
  after RESOLVE_DELAY 10 s (not on the boss's stage); run dry, the stage goes on unmastered; one mutator a stage from the
  second on, uniformly among the rift's not yet in play (the boss's stage among the boss's; ES2's three portals offer one
  each and the pilot picks, here the rift does). Mutators done: Enemy Regen (GetScaledHitpoints(5)/s against a raider's 200:
  2.5 % of the hull a second), Evasive (+50 % speed: `NpcShip.roleSpeedFactor`), No EMP (`SpawnSpec.empPoints`), Jarred
  Sensors (the plate's race), Hidden Health (`plateNameOnly`), Explosive Death (50 kinetic + 70 energy against a raider's 31 +
  24 DPS: 2.2 s of the dying ship's gun, `NpcShip.GunDps`, within its size clamp 20-50 m x 15 x 3.6, falling off), Repair On
  Kill (20 %), Strength in Death (+5 % speed and hull, at most 10), Nearsighted / Farsighted (`Target.damageFactor` 0.5
  beyond 1080 m / within 1800 m), No Lock (`untargetable`), Vengeance (a `detonator` role drone a kill, invulnerable with
  Explosive Death); the boss's Quantum Mend (teleport every 15-30 s, repairing until hit), Evasive Drift (`NpcShip.BoostAway`
  as often), Guardians (two strong fighters, the boss invulnerable while one lives). The boss: one of the entry's `bosses` (ES2's GetBossClassAndLevel picks its destroyer, drone carriers, Okkar corvette or
  Redeemer battleship), a capital ship parked (`ModCapitalShips.Spawn`), its hull `raiders` x `NpcTables.Hull(0, 0)`; else the
  pirate boss's hull formula and guns. Won: a crate of loot_types.CSV's RiftBoss 14-18 rolls x `RiftRun.LootFactor` (0.5 + 0.5 x the
  mastered share, after GetLootQuantityFactor) and `BattlePay`. Not done: Mines on Death (2-3 mines, 40 + 40, 100 m), Overheated
  Systems, Corrosive Death, Burst Bulbs, Phase Barrier, Stasis Snares, Apocalypse; the portals' choice; ES2's lunacy,
  nightmare mode and loot quality.
  **Rift looks** (2026-11-11, the user: Chorus's rifts in the Chorus systems): a mod rift entry's `"look"`
  (`Modding.ModEncounters.RiftLook`, pooled with the table; `RiftLookFor(system)`: one naming the system, else one with
  no `systems`) dresses a run: its `rift` model at the run's centre (`ModCrates.InstantiateFitted`, the look's models
  loaded with the orbits' through `ModWorld.ContainerModels`, facing the camera), its `skybox` in place of the orbit's
  (`OrbitBuilder.SetupSky(..., skyOverride)`, back by `SpaceLevel.RestoreOrbitSky` when the run is gone), and at each
  stage's end its `portal` where the stage's survivors were (`World.RiftPortal`: grows OpenS 0.6 s, holds HoldS 1.8 s,
  closes CloseS 0.8 s) as they vanish (ES2's portal to the next location). A Chorus portal material on either gets its
  refraction (`PortalRefraction.AttachIfPortal`). Tests `RiftLookTests`.
- **Containers** (remake 2026-11-03, for mods; stations.json `orbit.containers` -> `ModWorld.OrbitSpec.containerCount /
  containerCentre / containerSpread / containerBulletproof`, `World.LootContainer.SpawnOrbit` with the wreck field): after
  EVERSPACE 2's BP_ItemContainer (EContainerType OpenOnHit: ReceiveAnyDamage by the player or within 2 km ->
  OpenContainerAndDropItsLoot; OpenOnInteract, "Bulletproof Container", CanBeHit off; their InteractComponent:
  InteractRadius 10000 cm, InteractChargeDuration 0, bMustBeOnScreen, from the native constructor), the game's container
  model x3 as a radar object (`Target.RadarObjects`, neutral, lock plate "Container" / "Bulletproof container"): a shootable
  one has 1 hp and opens when it dies (the junk's burst), a bulletproof one is `invulnerable`; the action key (`FlightHud`'s
  prompt chain after mining: "OPEN", `LootContainer.InReach`, 360 m ahead of the ship) opens either. Opened, each stack
  is a crate of its own (`Crate.keep`, launched x2); the opened bulletproof shell stays without its Target. Loot: a
  freighter loot rolls (`WreckField.Loot`) by ES2's loot_types.CSV: a Container's 1-3 drops, a RareContainer's (the
  bulletproof one here) 2-4 (`LootContainer.RollsMin` ...). Not done:
  ES2's secure containers (OpenOnUnlocked, energized through conductors; the importer counts its armoured ones as
  bulletproof), its loot menu (everything spills), the open animation.
  Fixed loot (2026-11-05, EVERSPACE 2's unique_loot.csv): `containers.loot` (`OrbitSpec.containerLoot`, item references
  and amounts) on top of the rolls, an entry a container in turn (the bulletproof ones first), skipped once its key
  (`LootContainer.FixedLootKey`: station:entry) is in `Session.FixedLootTaken`, saved as `fixedLootTaken`, added when its
  container opens. Test `ModWorldTests.AnOrbitsFixedContainerLoot`. Models (2026-11-05, ES2's SK_Container_Generic_*):
  `containers.model` / `bulletproofModel` (`OrbitSpec.containerModel` / `containerProofModel`, checked in the mod) load with
  the mod crates (`ModWorld.ContainerModels` -> `ModCrates.LoadAll`; "<mod id>|<path>" keys), `LootContainer.Spawn`'s
  modelKey through `Crate.Model`, fitted to the race's container x `ModelScale`; `containers.materials` (ships.json's form)
  applied to the template as on a station model (`ModCrates.ApplyMaterials`). Test `AnOrbitsContainerModels`.
  Cloaked containers (2026-11-06, EVERSPACE 2's BP_Activity_InvisibleContainer / BP_InvisibleItemContainer, es2_re kismet):
  `containers.cloaked` (`OrbitSpec.containerCloaked`, at most 10 places, on top of `count`) are bulletproof ones (ES2's
  OpenOnInteract) with a rare container's rolls, first in line for the fixed loot, under the cloak (BP_Condition_Buff_Cloaked:
  `NpcCloak` with `anySurface`, any shader's texture) within `LootContainer.ShimmerM` (2 km) of the camera and not drawn
  beyond (the cloak's opaque texture stays off), no marker or lock (`Target.cloaked`, out of `RadarObjects`, skipped by
  `InReach`) until `Reveal`. `World.CloakedContainers` on the player's ship: within `NearbyM` (BP_Activity_Detect_Base's
  DistanceToPlayer 200 000 cm, at the places' 1:1 scale) "Container nearby" once (its WarningHeaderText), within `RevealM`
  (the container's InteractRadius 4000 cm x 3.6, below `OpenRangeM`) the marker (ShowMarker); opened, "Container found"
  (FoundContainer) and the empty shell shows. Left out: ES2's success sound, the location-secret count. Not tried in game.
  Secure containers (2026-11-06, EVERSPACE 2's BP_ItemContainer_Armored with ShotTriggersRequired, BP_ShotTrigger, es2_re
  kismet): `containers.secure` (`OrbitSpec.containerSecure`: at most 6, each `at`, 1-8 `triggers`, `ordered`, `retrigger`
  seconds) are bulletproof ones with a rare container's rolls (fixed loot after the cloaked ones'), `Locked` (skipped by
  `InReach`) until `Flight.ShotTriggerChain` has every trigger lit at once: a player's hit lights one (BP_ShotTrigger's
  DamageLimit: a `Target` with `HitFilter` 0, `Damaged` by the player); `ordered` (ShotTriggerChainPreviousOne): a hit while
  the one before is dark puts out it and those before (OnReset); `retrigger` (Retriggerable, RegtriggerDelay 3 s): a lit one
  goes dark after it. Then `Unlock` bursts it open (`ShipBurn.ManualBurst`, `Open`). `World.ShotTrigger`: a 7.2 m sphere
  (ES2's ~2 m x 3.6) flickering red, steady green when lit (MI_Blockout_Glow_Red_Flicker / _Green), no marker or lock.
  Energy sockets (2026-11-06, ES2's EnergyOrbsRequired / EnergyCoilSocketsRequired, BP_EnergyOrb_Socket, BP_EnergyCoil_Socket,
  BP_EnergyOrb_Dispenser, BP_Portable_Component): a secure container's `sockets` (at most 4, each `at` and `orb` = its
  dispenser's place or `coil` = a loose coil's) must all be filled too (`CheckUnlock`; triggers optional). `World.EnergySocket`
  takes the first sphere or coil of its kind within `ConnectM` (ConnectionDistance 1000 cm x 3.6) and keeps it (`Portable.Seat`).
  `World.Portable`: carried `CarryBehindM` 30 m behind the ship (a lerp, the magnetic field), a sphere gone after `OrbLifeS` 40 s
  (EnergyOrbLifetime) unless seated. `World.OrbDispenser` hands a new sphere (straight onto the ship) while none of its own
  is about. `World.CarryPuzzle`: the HUD's prompt after the containers' OPEN (FlightHud / `Interact`): carrying, "DROP";
  else a loose one or a ready dispenser within `OpenRangeM` ahead, "GRAB". Markers: dispensers, sockets and loose ones are
  radar objects (ES2's HUD markers). Throwing (PortableComponent::Detach bFling / bKeepMomentum): while carrying, the HUD
  sets `WeaponSystem.PrimaryBlocked` (left to mining's when it's mining) and a primary fire press (`GameControls.FirePrimary`)
  throws it (`CarryPuzzle.Throw`, `Portable.Release(true)`: its carried velocity + `FlingMs`, FlingStrength 20 000 cm/s x 3.6,
  along the nose); DROP lets it go with its velocity; loose, it drifts on with `Portable.Damping` 0.2 (the rift mines' UE
  damping), and a socket takes it in passing. Not on touch (the fire button is SetPrimaryHeld). Test
  `AThrownSphereKeepsItsMomentumAndFliesOn`.
  Rotation (2026-11-07, the user asked whether ES2 turns carried things: `UPortableComponent::Attach` / `Detach`
  decompiled, the flag offsets from the `NewProp_*_SetBit` setters, 0x55c / 0x55d / 0x55e, the values from the blueprints):
  ES2 holds a carried thing on a physics constraint whose linear drive pulls its centre of mass, so the pull never turns it;
  `bLockObjectRotation` locks the three angular axes (it turns with the ship, keeping the turn it had when grabbed:
  BP_Portable_EnergyCoil and its Unstable kin, the detonator, the reflector debris), else they are free and it keeps its spin
  (the sphere, the conductors, rocks, the other orbs; the mining-cable coil sets it false). `bSameOrientationAsActor` (+
  `bAlsoSameUpAsActor`) would face it the ship's way on the grab and the snap: only the reflector debris sets it. A drop or
  throw keeps the spin (`Detach` bKeepMomentum zeroes it only when not kept), slowing with AngularDamping 0.1 (the coil's
  and BP_Conductor_Portable's BodyInstance). ES2 has no control to turn a carried thing and its sockets keep the turn a
  thing arrives with (BP_PortableSnap_Base only moves it). The remake: `Portable.LockRotation` (the coil) turns with the ship
  (`HeldTurn` at the grab, the spin measured each frame, `SpinBetween`), the rest keep their spin (`Turned`), loose ones slow
  by `AngularDamping` (`Damped`), a socket stops it. The remake has no collisions to start a free one spinning, so only a
  coil let go mid-turn tumbles. Tests `ALockedCoilTurnsWithTheShipAndTumblesOnWhenLetGo`,
  `ALooseSpinSlowsWithTheCoilsAngularDamping`.
  Conductors (2026-11-06, ES2's ConductorReceiverRequired, UConductorComponent in ES2_classes.hpp, BP_Conductor_Source /
  _Static / _Portable / _Receiver): a secure container's `conductors` (`ConductorSpec`: `sources`, `statics`, `portables`,
  `receivers`, at most 12 each, `[x, y, z]` or `[x, y, z, radius]`; `radius` 4000 / `receiverRadius` 40 game units, the
  blueprints' 20 000 / 200 cm) must have every receiver energized too. `Flight.ConductorGraph.Energized`: two nodes link when
  either lies in the other's sphere, a breadth-first walk from the sources (`feeder`: each node's link back, for the beams).
  `World.ConductorNet` runs it each frame: a reached receiver charges `ChargeS` 1.5 s (ChargeTime) and stays energized while
  reached; all energized, every container on the net checks (`CheckUnlock`); nets with the same places are shared (`Key`).
  Beams: a LineRenderer from each energized node to its feeder; nodes glow when energized; sources and receivers are radar
  objects. Portable conductors are `Portable.Kind.Conductor` (carried, dropped or thrown like a coil, never socketed), slowing
  with `ConductorDamping` 0.1 or `ConductingDamping` 3 while energized (NormalDamping / ConductingDamping). Tests
  `ConductorsCarryEnergyAlongLinkedChains`, `ModWorldTests.ASecureContainersConductors`.
  Puzzle sounds (2026-11-06, ES2's cues): `containers.sounds` (`OrbitSpec.containerSounds`, roles
  `ModWorld.PuzzleSoundRoles`: grab, hold, drop, throw, dispenser, conductor, unlock, each a mod sound) set by
  `LootContainer.SpawnOrbit` (`World.PuzzleSounds.Use`, null = silent); 3D (`MinM` 60 / `MaxM` 1500 m, linear) at the
  object: grab (S_SC_Grab_Hold) and the hold loop while carried, drop (S_SC_Grab_Leggo) / throw (S_SC_Grab_Throw), the
  dispenser's loop (S_SC_OrbDispenser_Loop), an energized receiver's hum (S_SC_3D_ConductorBeam), the secure container
  opening (S_SC_Container_Armored). ES2's shot triggers have no TriggerSound placed: silent there too. The importer writes
  es2_puzzle_<role> from the cues' waves on every orbit with secure containers. Test `AnOrbitsPuzzleSounds`. Left out: the Okkar pipes' box shape
  (the importer gives them a sphere), seesaw toggles, conductor capsules, layers in the remake (the importer filters by
  them), the trigger sound, the multi-activation links, the sockets' laser beams and the fire / ice orb variants' fields. Tests
  `HazardTests.ShotTriggers*` / `ASocketTakesItsKindWithinReach`, `ModWorldTests.AnOrbitsSecureContainers` /
  `ASecureContainersEnergySockets`. Not tried in game.
- **Traffic lanes** (remake 2026-11-03, for mods; stations.json `orbit.lanes` -> `ModWorld.LaneSpec`, `Flight.TrafficLane`
  plain (a Catmull-Rom path walked by distance, 16 chords a segment; open paths turn over at their ends),
  `World.TrafficLanes` attached with the containers): after EVERSPACE 2's BP_SplineTraffic (Count 10, BaseSpeed 8000 cm/s,
  TwoLanes with LaneOffset 2000 cm (x3.6 here, for the ships' size), ClosedLoop / DoUTurns, UnitHealth 50, RespawnDelay
  30 s, a destroyed unit TryTriggerWantedSystem(1); its units are SM_Traffic_* static meshes, physics-knocked when rammed):
  the ships are the lane's `ships` or the system race's fighters (`NpcTables.RandomFighter`), models only plus a Target of
  `TrafficLanes.HitPoints` (ES2's UnitHealth 50 over its raider's 310 of a pirate raider's hull, `NpcTables.Hull(0, 0)`) with no marker; destroyed: `Explosion.Spawn` x0.6,
  `Standing.ApplyDelict(system race, 1)` unless an NPC did it, back after 30 s. Not done: ramming them aside, their engine
  sound, ES2's random glow colours and its traffic meshes.
- **Hazard volumes** (remake 2026-11-03, for mods; stations.json `orbit.hazards` -> `ModWorld.HazardSpec`, `Flight.Hazards`
  plain, `World.HazardZones` on the player's ship, attached with the wreck field): after EVERSPACE 2's BP_HeatDamageVolume
  (DamagePerSecondMax 200 x (1 - d / SphereRadius)^DamageFalloffExponent 2 each DamageInterval 0.25 s; its overheat buildup
  into Scorching, equipment efficiency, not taken) and BP_RadiationField (BuildupDuration 5 s into
  BP_Condition_Debuff_Radiated: MaxHitpoints_Hull x 0.85 a token, TokenLimit 10, kept beyond the location, docking removes
  it): `heat` (dps x falloff, through the shield, `Target.Damage` as an NPC hit; `raiderDps` instead: that many x
  `NpcTables.RaiderGunDps`, ES2's DamagePerSecondMax 200 being GetScaledDamage by the location level like its NPCs' DPS, so
  200 / the Outlaw raider's 55), `radiation` (`Hazards.RadiationTokens`,
  the hull capped at maxHull x 0.85^n in every orbit, `StationLevel` clears it on docking). HUD lines on entering and per
  token. 2026-11-06, ES2's BP_FrostField / BP_CorrosionField / BP_DamageField:
  `frost` (BP_Condition_Buildup_Frost: `Hazards.FrostStep`, 5 s inside -> frozen 6 s as the web's slow, `Target.SlowBy` at
  `FrozenFactor` 0.15; drains over DrainDuration 60 s), `corrosion` (the rift field's rule: `RiftRun.CorrosionDebuffS` 8 s
  after leaving, a tick every `CorrosionTickS` 0.95 s past the shield of `raiderDps` x `RaiderGunDps`, default
  `CorrosionTickSeconds` = intensity 5 / 55; `PlayerDebuffs` lifts it), `damage` (DamagePerSecond 20 a second, no falloff;
  the importer gives ES2's capsule as a sphere of its radius). Not done: ES2's lightning fields (a storm effect), acid
  sacks, lightning plants and meltable ice (props with ES2's models), the energy restore fields (in no ES2 level).
  Looks (2026-11-06, `World.HazardLooks`, after ES2's fields: particles and an inside post-process, no surface; the
  materials' compiled shaders read in es2_re/fxmat, ShaderDump + disasm): Unity particle systems in the volume's space, its
  sphere the emitter, prewarmed. Clouds are GoF2/HazardCloud (additive; the Center vertex stream seeds each one;
  procedural noise for ES2's textures): mode 0 M_CorrosionField_Cloud (2 octaves of |gradient noise| at uv x 3 drifting
  with time x 0.2, ^1.5 squared, in the disc 1 - 2 r), mode 1 M_RadiationField_Cloud (dots where one octave of simplex
  noise at uv x 20 peaks, x 10 saturated, in a noise-wobbled disc), mode 2 M_WebField_Plasma (a flowed noise squared,
  ^ 1 / disc^3: wisps). Colours ES2's: corrosion P_CorrosionField (0.84, 1, 0.09; 5 clouds/s for 2-4 s, 1-2 x the radius;
  bubbles of particles.png cell 3), radiation NS_RadiationField (RadiationColor (1, 1, 0.39); sparks, cell 61), frost
  NS_FrostField (0.19, 0.77, 1; wisps, glints), heat a faint turbulence haze (remake: ES2's heat volumes have none),
  damage GoF2's fire sprites and embers (ES2's: the burning mining prop). The corrosion clouds' refraction is left out.
  Inside (GoF2/HazardVolume, added, the volume's sphere drawn Cull Front / ZTest Always while the camera is within it):
  frost M_Condition_Frozen_PostProcess (vignette (|uv - 0.5|)^1.5 through the contrast curve 3, x the frost revealed by
  saturate((f - (1 - Opacity)) / Opacity), x f^2; procedural ice cells for T_Grunge_Frost_001's R; Opacity = the buildup,
  whole while frozen), radiation M_Condition_Radiated_PostProcess (the edges' glow, two scrolling noises ^ 1 / distance x
  RadiationColor x 5 x Opacity^1.5, a grain x 0.3 x distance^3 and sparse noise blobs x Opacity^2; Opacity 0.3 -> 1
  toward the next dose); heat BP_HeatDamageVolume's BloomIntensity 2: a global Volume at priority 60 with the scene's bloom
  x 2, its weight the camera's depth (1 within 85 % of the radius).
- **Lightning storms** (remake 2026-11-06, for mods; stations.json `orbit.storm` -> `ModWorld.StormSpec`, `World.OrbitStorm`
  attached with the ambience): after EVERSPACE 2's BP_LightningField (AttachToCamera, Frequency 1, Radius 400 000 cm,
  HeightPercent 1, VolumeSurfaceOnly, ThunderSoundSpawnChance 0.2) and P_LightningField: flashes at random
  (`NextFlashMs`: exponential, `frequency` a second) on a cylinder round the camera (`FlashOffset`, `radius` game units,
  kept within 0.8 x the far plane), each a glow (particles.png cell 3, 1-10 km for 0.1-0.2 s) and a bolt (khador_jump's
  big bolt, EmpSparks' tile 11; 2-6 km for 0.25-1 s) x `scale`, blue-violet (0.1, 0.34, 1) to orange (1, 0.29, 0.05) over
  the life x `intensity` (ES2's ColorOverLife); a mod `thunder` sound 0.4-2 s after a flash at `thunderChance`. Effects
  only: no damage or EMP.
- **Minefields** (remake 2026-11-06, for mods; stations.json `orbit.minefields` -> `ModWorld.MinefieldSpec`,
  `World.OrbitMinefield` lays them after the storm, one `World.OrbitMine` each): after EVERSPACE 2's BP_Minefield (Radius
  25 000 cm, AverageMineDistance 12 000, MaxMineAmount 40; 60 kinetic + 60 energy, _Web 10 + 5 with WebDuration 4, _Cryo
  90 + 30) and its proximity mines. `count` (1-40) mines at random in the `radius` sphere round `centre` (`Places`: uniform in
  the ball, the best of 8 tries kept 0.48 x radius x (40 / count)^(1/3) apart, ES2's spacing share), still but bobbing, the
  rift's mines' numbers (`RiftRun.Mine*`: armed after 1 s, a 0.5 s blinking fuse within 360 m, a 144 m blast less towards
  the edge) and drawn as them (`RiftHazards.Sphere`), coloured by kind. The field's size is at the mines' 3.6 scale too
  (default `radius` 18000 units: ES2's 25 000 cm x 0.2 x 3.6; the importer likewise): ES2 spaces its mines 120 m apart
  against a 100 m trigger, and at 1:1 against the 360 m trigger a whole field went off at once. A shot sets a mine off
  (a one-hit `Target`, BP_ProximityMine_Base's Health). The blast is `raiderSeconds` x
  `NpcTables.RaiderGunDps` (default by kind, `RaiderSeconds`: ES2's BaseDamage over a raider's 55, 120 / 55, a web mine
  15 / 55); a web mine also webs (`NpcRoles.WebSpeedFactor` 4 s), a cryo one freezes (`Hazards.FrozenMs` / `FrozenFactor`),
  a corrosion one leaves Corrosive Death's small `RiftField`, a thermal one reaches 1.5 x. Player's ship only. They add
  danger, so `Laid` gates each field per visit: the system's security <= `maxSecurity` (default 1, risky or dangerous),
  `Session.Rank` >= `minRank` (default 4) and a roll under `share` (default 0.5). Not tried in game.
- **Orbit props** (remake 2026-11-06, for mods; stations.json `orbit.props` -> `ModWorld.PropSpec`, `orbit.propMaterials`,
  `World.OrbitProps.Spawn` after the wreck field): static models (the mod's glTF, loaded with the mod crates:
  `ModWorld.ContainerModels`) at `at`, turned by `rotation` (Unity's Euler degrees in the orbit's Unity frame:
  `Quaternion.Euler`) and fitted to `size` game units at their largest side (`ModCrates.InstantiateFitted`), each a box
  `Obstacle` in its own frame as the wreck hulls; at most 60 an orbit. First for EVERSPACE 2's unique asteroids: the
  importer's `sectors.level_props` (the 16 most placed SM_Asteroid_Rock_*_Unique_* meshes, their placed rotation from UE's
  rotator through `unity_euler`, scale x the mesh bounds; 878 rocks in 89 orbits). Test `ModWorldTests.AnOrbitsProps`.
  A rock's mesh frame is the glTF's (asymmetric props' facing not checked). Not tried in game.
- **Acid pouches** (remake 2026-11-06, for mods; stations.json `orbit.acidSacks` -> `OrbitSpec.acidSacks`,
  `World.AcidSackBase.LayOrbit` after the minefields): after EVERSPACE 2's BP_AcidSack_Base / BP_AcidSack "Acid Pouch" (es2_re
  kismet). Each base (a dark green sphere, `StalkM`) grows a pouch (`Portable.Kind.AcidSack`); every SpitIntervalMin..Max
  8-13 s it charges SpitChargeDuration 2 s and spits its ConditionField, BP_CorrosionField (`AcidSackBase.Corrosion`:
  Corrosive Death's small `RiftField` on the player plus `World.ShipCorrosion` on the NPC ships inside, the rift's ticks).
  GRAB pulls it off (CarryPuzzle); thrown (primary fire) it bursts on the first NPC ship within `Portable.BurstM` 30 m or
  after `BurstAfterS` 8 s (its ImpactEvent: BP_Explosion_Corrosion and the same field); a taken pouch grows again
  MinRegenerationTime..Max 4-6 s + RegenerationDuration 2 s later. The importer spreads each location's bases x 3.6 about
  their centre (the field's scale). Tests `AcidCorrodesNpcShipsNotThePlayersOrProps`, `ModWorldTests.AnOrbitsAcidPouches`.
  Left out: the pouches' mesh and cable, the spit's charge swelling. Not tried in game.
- **Ambience zones** (remake 2026-11-05, for mods; stations.json `orbit.ambience` -> `ModWorld.AmbienceSpec`,
  `World.OrbitAmbience`, attached with the hazards): after EVERSPACE 2's BP_MusicTrigger OverrideAmbience (its inner /
  outer spheres round stations, factories, cargo wrecks, wreck fields: a SoundCue looping one of its waves by
  SoundNodeRandom, a SoundNodeDelay of DelayMin..Max over a SoundNodeRandom of adds mixed in at its InputVolume). Each zone:
  two 2D AudioSources (its loop from a random start, its adds as PlayOneShot), volume x `OrbitAmbience.Weight` (1 within
  `radius` of `centre`, fading to 0 over half the radius more; no centre: everywhere) x `Settings.SfxVolume`; the clips are
  the mods' (a loop `ModMusic.Track`, kept compressed, else `ModSounds.Named`, decoded; the adds sounds), looked up each
  frame until loaded. ES2's planet-side ambiences don't apply (GoF2
  never lands). Test `ModWorldTests.AnOrbitsAmbienceZones`.
- **Menu order** (`Hud::initHudMenu(3)`): outside the alien orbit Asteroid field, Station, Jumpgate, 573 **Waypoint** (a
  player route not finished: the autopilot follows the route, "Target: Waypoint"), "Destination: X"; then every named
  docking target (also in the alien orbit). The original's only restriction is no menu in mission type 0xb7 (the
  Supernova Challenge, see "Supernova add-on").
  Remake: where the menu would be empty (the alien orbit: no docking target there, `Navigation.MenuEmpty`) the autopilot
  button is dimmed (`nav-button--dim`) and Q / the button don't open it; it still turns a running autopilot off.

- **Time speedup near hostiles** (Gameplay, off by default): in single player with time compression,
  `Settings.HostileAutopilotFastForward` waives hostile radar contacts only while autopilot is active.
  The option is unavailable with Ship cruise (including single-player cruise), multiplayer and co-op.
  Manual locked-object flight, mining/docking approaches without autopilot, jump/drive/device and
  near-arrival restrictions retain their existing behavior. This does not grant invulnerability or change radar hostility.

- **Time speedup near hostiles (UI)**: Ship cruise disables the row and preserves its value for Time speedup. Multiplayer/co-op
  still disables the control and rejects the simulation override.
