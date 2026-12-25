# Free flight

Mouse aim is available in Original, Free and Chorus flight. It reuses the view-aim direction, but Free and Chorus feed it
through their own turn rates and ramps. In mouse aim, and in Free flight's mouse steering (`ShipController
.GunsFollowCrosshair`; EVERSPACE 2's own controls: the crosshair moves on the virtual joystick), the main guns fire at the point under the crosshair, up to 22.5 degrees off the nose
sideways and up / down each, and along the edge of that range past it: EVERSPACE 2's guns
(`UWeaponComponent::SetDesiredFocusLocationFromDeprojectedCrosshair`, `AWeaponBase::GetAimDirection`; the constructor's
defaults, no blueprint override found). With a lock the shots cross it at the locked ship's distance. The lock
box, the lock ring and the beams' auto-aim go with it; Original flight's and Chorus flight's steering, launchers and missiles keep the nose. ES2's own auto-aim
isn't copied. VR eye aim keeps its four-degree cone (`Settings.EyeAimConeDegrees`). Tests: `MouseAimTests`,
`MouseCrosshairFlightTests`.

Notes moved from `CLAUDE.md` (its index lists every notes file). Code comments citing `CLAUDE.md "<section>"` mean the section or bullet of that name here.

## UI and platforms

- **Free flight** (remake). Under Options > Controls > Flight style, choose "Free flight (EVERSPACE 2 style)"
  (`Settings.FlightStyle` 1). Original is the default. The choice affects only your own ship in single player
  and multiplayer. Free flight is modelled after EVERSPACE 2. Its numbers come from recordings of the game
  measured by `Reference/tools/es2flight/es2measure.py`
  and from its asset values, its velocity step (2026-10-25) from the game's decompiled
  `UShipMovementComponent::ApplyControlInputToVelocity` and `BP_Ship_Player`'s tick
  (`Reference/research/es2_flight_measurements.md`, "The decompiled movement"). `FlightModel.StepFree` (plain C#):
  thrust / strafe / up-down held instead of a throttle, in the ship's frame: top speeds forward the original's 2 u/ms
  (100 m/s; EVERSPACE 2's cockpit speed gauge read 343 km/h = 95.3), backward, strafe and up / down x0.5 (the gauge: 172
  km/h each; they follow the forward one, so a boost raises them too); the input clamped to length 1, so thrust and
  strafe together share one top speed in their direction (79 m/s, not 100 and 50 apart); the thrust accelerates along
  the asked direction at A (1 - p^3) (p the speed that way over the top speed that way, EaseAccelerationExponent 3;
  forward A = 132 m/s^2, the others 90 m/s^2 over their half top speed: fitted to the gauge and the distance readout
  within ~1 m/s; at handling 100, sqrt-scaled by the handling, shrunk by `AccelMs`); the speed then capped to what is
  asked, or to what it was when already faster. Turning: every axis (roll too) at
  EVERSPACE 2's 125 deg/s at handling 100 (scaled by (H / 20)^0.75, `FreeTurnExponent`: a bare Rhino 51; softly capped
  there, only a tenth of the rest counting, `FreeTurnAboveShare`: an Inflict 127 instead of 148, a Dace with the Pulsed
  Plasma Thrust 146 instead of 335, players' feedback 2026-10-16: the nimble ships whipped round; the steering
  sensitivity option x0.6..1.6, 1 at its default, read from `Settings.Sensitivity`: `FlightModel.Sensitivity` is the
  original's ramp setting, a fixed 2.7 under mouse steering, which turned free flight x1.6 too fast; x0.85 boosting,
  measured), reached by a linear 400 ms ramp (`FreeTurnRampMs`, measured in
  EVERSPACE 2's cockpit view, which follows the ship rigidly); speed doesn't change it. No auto-level (Level out still
  works). Inertial dampeners (`ShipController.Dampeners`, toggled by
  `GameControls.Dampeners`, on at start): the velocity is turned toward the asked direction (the game's TurningBoost =
  forward acceleration / 6000 cm/s^2 = 2.3 per second, x (1 + cos) / 2, so a turning ship's velocity follows its nose)
  and a speed above what is asked brakes along the velocity at a quarter of the forward acceleration (34.6 m/s^2: the
  measured 33), up to 90 % less while thrusting the way the ship moves (InputInheritInertia, x 1 - 0.9 cos^2) and faster
  above the top speed by (speed / top)^1.67 (a boost's speed runs down in about a second); off: no braking, no turning
  boost and no ease, so the ship keeps its momentum and the thrust adds to it up to the top speed, only steering it
  beyond. A
  held boost on an energy pool: to the booster's original boost speed x 3.2 / 3 (`FreeBoostFactor`: the Me'al's x3 is
  EVERSPACE 2's measured x3.2, the gauge's 1110 of 343 km/h; Linear / Cyclotron x1.6, Synchrotron x2.67, Polytron x4.27;
  a booster without a boost speed x3.2), at x1.63 the forward acceleration (fitted: 215 m/s^2), a full pool lasts the
  booster's duration (attribute 27; 3.5 s without one: EVERSPACE 2's boost lasted 4.5 s held, so its equipment sets it)
  and refills in its recharge time, restarts from 20 % and only on a fresh press after running empty (`BoostHeld`,
  `BoostRechargePercent` = the pool). The forward
  thrust held is `Throttle` (0 with no key, whatever the momentum) and the forward speed `MoveSpeed`; with no forward
  thrust and no boost the main engines are off (`FlightModel.EnginesOff` -> `EngineDrive.Off`: mod flames shrink into the
  nozzles, the nozzle / throttle glows go dark, `ShipExhaust` stops, `ShipController.UpdateEngineParts` stops drawing the
  model's player engine parts (Renderer.enabled, not the jets), `NetPlayer`'s engine flag), so a ship at rest or coasting
  burns nothing; after the launch / arrival fly-in the ship comes to rest (`ShipController.freeSettle`: braked like the
  dampeners even with them off, until the player thrusts). With the dampeners off the thrust never pushes past the top
  speed (the game's cap: what is asked, or the speed it already had). The sideways part of the
  move goes to `StrafeSlide`, so the chase camera stays square behind a sliding ship. `ShipController.FreeFlightActive`: the
  option with keyboard / mouse, a controller or touch (see "Free flight on touch"; tilt and VR keep the original); the
  autopilot, the launch / arrival
  camera, the turret view, the dodge and computer control (mining, object docking) run the original path and hand back
  the velocity (`SyncFree`). Mods can tune each style or set the style (see "Mods", Flight styles). The mouse: EVERSPACE
  2's virtual joystick (`ReadVirtualStick`: the mouse moves a reticle
  inside a circle of 0.5 x the screen height, `StickRadius`, EVERSPACE 2's measured ~0.52: the rate grows linearly with the
  reticle's offset; it stays where the mouse leaves it; beyond the mouse steering dead zone (a hard one, not rescaled, like
  the game's ~8 % of the screen height) the deflection is the whole offset over the radius (measured to 478 px: 0.229 deg/s
  per px, linear); still during free look, centred while the autopilot steers; the HUD
  draws the circle, `.mouse-stick`, faded in as the aim dot nears it (from 60 % of the radius, full at 90 %, 150 ms in,
  400 ms out; always shown it read as a second radar ellipse, shown for any steering it came up for every small
  correction; `FlightHud.UpdateStickRing`). The chase camera follows free flight faster by `FlightModel.FreeTurnSpeedup`
  (the free top turn rate over the original's full-stick rate, ~2.4 for an Inflict) and keeps the turn slide at the
  original's size (`ChaseCamera`): tuned for the original's rates it fell behind and the ship swung to the edge of the
  picture. Free look while held
  (`GameControls.FreeLookHold`, `FreeLookCamera`; both styles; in free flight the aim is ignored meanwhile). Its own key
  layout (`GameControls.FreeFlightDefaults`, overrides under `controls_bindings_free`, `ApplyStyle` on the option's
  change): W / S thrust, A / D strafe, Space / L-Ctrl up / down, Q / E roll, L-Shift boost, Z dampeners, L-Alt free
  look, LMB / RMB fire, R autopilot menu, Tab actions menu, H fast-forward; controller: left stick thrust / strafe, right
  stick aims, LB / RB roll (up / down unbound), the rest as before; the original-only rows (throttle, brake, strafe
  left / right) and the free-only rows hide in the other style's bindings list (`ControlRow.visible`); the Key bindings
  page's first line names the layout shown ("Key layout: ...", `bindingsLayout`), and its Reset resets only that layout.
  EVERSPACE 2's own defaults (its Input.ini) match the layout but for Z (its photo mode; its dampener toggle has no
  default key). Verified in Play mode before the measured numbers (keyboard events and a virtual controller): thrust, the
  dampened stop, the drift with the dampeners off, strafe and up / down, the roll, the right stick's turn, the boost's
  pool, the hints and the circle; the measured numbers checked on `FlightModel` alone (125 deg/s in 0.23 s, forward / strafe
  against the gauge within 0.04 of the top speed at every sampled time, the 3.0 s stop, reverse half the forward speed).
  Played in Play mode with the measured numbers (2026-10-10, the Phantom, handling 150; keys held by
  re-queueing the keyboard state before every Input System update, the Input System set to ignore focus for the test): 100
  m/s forward reached as the cubic ease predicts (90 % 0.77 s, 99 % 1.12 s), stopped in 2.96 s; strafe and up 50 m/s,
  stopped in 1.48 s; the boost 209 / 306 / 320 m/s at +1 / +2 / +3 s, braking 33 m/s^2 after it; the heading turning
  153.1 deg/s (125 x sqrt(1.5), the square root of then; now 169); the mouse's yaw the offset's horizontal share of the radius x the top rate (94.1 / 55.6
  deg/s for 232 / 137 px of 377), nothing back in the dead zone.
- **Free flight camera** (remake, 2026-11-10, the user's request; Graphics "EVERSPACE 2 camera in free flight",
  `Settings.Es2FreeFlightCamera`, on by default; `Es2ChaseRig` (plain C#), `ChaseCamera.PlaceEs2`): in free flight the
  chase camera is EVERSPACE 2's third-person one, from `BP_Ship_Player`'s blueprint dump (`CameraDynamicsTick` 273795,
  `UpdateCameraRotationLag` 270308, `UpdateFOV` 281965, `UpdateBoostCameraBehavior` 275355) and the exe
  (`UMathLib::ESRInterpToDynamicTarget` 0x1418b6544, disassembled). ES2's rig: `CameraTPRotationPivot` PivotX ahead of the
  ship (DT_ShipSettings 3000 cm) with an absolute rotation, the far arm (2800 cm, socket (0, 0, 600)) hanging the camera
  behind it, the camera looking along the pivot's rotation (no look-at point). The pivot's rotation lags the ship's by
  `ESRInterpToDynamicTarget` (the lag angle grows with the target's move over the frame and decays by 10^X a second in
  1 ms substeps, the frame capped at MaxPhysicsDeltaTime 1/30 s; the remake scales the cap with fast-forward), X the
  stiffness slider's default 5 (Low / High 3 / 10; the steady lag w / (X ln 10) = w x 0.087 s, the ~0.07 s measured;
  DT_ShipSettings' 12 is not used): the whole rotation, so the camera rolls with the ship (no horizon). The pivot
  trails the velocity: (PivotX, 0, 0) - the ship-frame velocity / 20 (lerp(15, 25, slider 0.5)), clamped back 10 m /
  ahead 3 m, aside 20 m, down 20 m / up 3 m, VInterpTo speed 4 (free flight's `FreeVelocity`, a dodge's slide too). The
  camera turns a moment after the ship and swings round the point ahead, so in a turn the ship slides across the view
  while the aim stays near the middle. The remake sizes the rig by the hull: the ship-to-camera distance and height are
  the hull's chase offset (`PlayerHull`), the pivot and the velocity offset scaled by that distance over ES2's 28 m arm.
  FOV: ES2's are horizontal; the boost eases toward +15 deg x boosting x max(camera forward . velocity direction, 0),
  the cruise toward +20, both FInterpTo speed 2, added to the horizontal width of the Field of view option
  (`Es2ChaseRig.WidenVertical`). The arm is dollied for the Field of view option (UpdateFOV: D tan(base / 2) / tan(fov / 2),
  base the original's FOV), so the ship keeps its size at any FOV (ES2's boost FOV isn't). The arm's collision probe
  (ProbeSize 200 cm, at the rig's scale; `ChaseCamera.Probe`, shared with the docked free look's clamp: hull meshes and
  collision volumes) pulls the camera in front of what lies between it and the ship; the ship is hidden while the camera
  is within 50 cm of its bounds (`Es2HideHull`, the hidden layer the cockpit view uses). Views (`FreeLookCamera.Cycle`,
  ES2's ICycleCameraView): the standard view is the far one and the camera button goes on to the close one
  (`ChaseCamera.es2Close`, DT 2000 cm arm, socket 500 cm, in proportion to the hull's far view; "Close view" in 13
  languages), then the turret views and free look; the cockpit view is the remake's (held button / F2). Free look
  (ISetFreelookEnabled, `FreeLookCamera.es2Look`, not docked at an object, where the original's orbit stays): an arm
  (DT 2000 cm at the rig's scale) on the ship's pivot, rigid with the ship, starting 15 deg above, pitch within +-89 deg,
  the yaw free, at the remake's orbit rate per pixel (its input options); the zoom in ES2's 200 cm steps (a wheel notch;
  a pinch 1 m per 20 px, the zoom binding 15 steps a second) between 2 m plus the hull's reach and 100 m, FInterpTo 12;
  `ChaseCamera` blends it over the running chase rig with FreelookBlendTimeine (0.33 s, EaseInOut exponent 2) and back
  out on release (no snap). Shakes (`Es2CameraShake`, the dumped legacy Matinee assets in
  /Game/Blueprints/Effects/CameraShakes: sine / Perlin oscillators, rad/s, cm and degrees, camera-local, blend in / out,
  single instances re-issued every frame last while asked for): IdleFlight at the speed's share of 100 m/s (FInterpTo 1,
  not in free look), Boost_001 every boosting frame, BoostInit at a boost's start, CruiseMode_Start / CruiseMode_Rumble
  (x0.15) with the cruise, Hit_001 x0.5 for a hit or a collision (`ChaseCamera.Shake`'s 6-unit calls; its own shots don't
  shake), AccelerationSway_001 in the cockpit view (the acceleration's share of 100 m/s^2, FInterpTo 8); scaled by the
  Camera shake option and the class (`ClassScale`: a heavy hull towards ES2's Heavy 0.8); in the cockpit the location
  amplitudes x FirstPersonScale 0.05 (the sway 1); location at the rig's scale. Explosions keep the remake's rumble.
  ES2's own hit-shake caller wasn't found (the 0.5 is from the camera's research); its collision shakes (Collision_Hull /
  _Shield, x the collision's strength) aren't told apart from hits. Kept from the remake: `SoftReturn`, VR, the turret
  view, the docked orbit, the haptics, and the original flight style's chase camera. Not ported: ES2's first-person view
  without the cockpit, the jump-drive shakes (the remake's jumps take the camera over), the user stiffness slider. Tests
  `Es2ChaseRigTests` (the steady turn's lag at 30-240 fps, the roll followed, the frame cap, the velocity offset's clamps,
  the swing round the pivot, the boost's +15 deg, the dolly, the blend's ease, the shakes' weights, lifetimes, amplitudes,
  the cockpit's scale and the class scale).
- **Chorus flight** (remake, 2026-11-11, the user's request: "port Chorus stuff like ES2"; Options > Controls "Flight
  style", now a choice Original / Free flight (EVERSPACE 2 style) / Chorus style, `Settings.FlightStyle` 2,
  `FlightStyles.Chorus`; `FlightStyles.IsFree` is true for it, so it runs free flight's whole path: `ShipController.
  FreeFlightActive`, `StepFree` handing over to `FlightModel.StepChorus` while `Model.ChorusFlight`, `SyncFree`, the HUD,
  the ES2 camera, mods' free bonuses). After Chorus (Deep Silver FISHLABS, UE 4.26), decompiled from the player's
  install (`Reference/research/chorus_flight.md`: USteeringComponent's UpdateLinearVelocity / UpdateAngularVelocity /
  TickComponent and constructor, BP_Player_Ship_Base / _Phoenix's curves, UBoostComponent's tick, the player
  controller's drift / boost buttons). Chorus's speeds are kept as shares of its 140 m/s top speed, so they scale with
  the ship's own (the user chose scaling over Chorus's raw m/s): forward-only thrust, W asks for the top speed and S
  brakes, both along speed-keyed curves at a constant rate (MoveTowards; the input's size scales the rate, not the
  target): standstill to top 1.01 s, let go and it coasts to rest in 2.0 s, the brake 1.02 s, no reverse; the turn rate
  keyed by the forward speed (x0.5 at rest, x1 from half to full speed, x0.7 at 1.5x, x0.35 at 2x; 108 deg/s against
  free flight's 125 at the same handling scaling), reached in 0.2 s (the game's SteerAccelerationTime default) and
  dropped at once when the input is let go, eased or reversed (`bHasAngularDeceleration` false); the roll at once; a
  held boost (a booster needed, as everywhere in the remake) to x2 at the BOOSTING curve (x2 in 0.47 s), no energy, at
  least 0.6 s, angular acceleration x0.66; a held drift (the Drift row, Space / LB): no thrust, no lateral damping, the
  world velocity kept while the nose turns (up to x1.2 the turn rate), slowed only above the top speed; on release a
  recovery pulls the forward speed back up at 1.57 tops/s to what it had (at most the top speed) while the sideways part
  fades (LateralVerticalDeceleration by the whole speed: 0.75 tops/s); pressing the drift stops a boost, pressing the
  boost ends a drift. Its own key layout (`GameControls.ChorusDefaults` over free flight's, overrides
  `controls_bindings_chorus`): A / D the remake's dodge (Chorus's dash), Space drift (Chorus's right mouse button is the
  secondary fire here), the controller's LB drift, no strafe / up-down / dampeners rows (hidden) and no roll on the
  controller. HUD hints DRIFT (HOLD) and DODGE instead of strafe / up-down / dampeners. Tests `ChorusFlightTests` (every
  timing above integrated by hand, the min boost, no booster, turn ratios, ramp and snap, drift and recovery, the
  layout, the names). Later the same day:
  - **Travel boost:** L-Ctrl (`travelBoost` row, Chorus layout only), `FlightModel.ToggleTravelBoost`. It's Chorus's
    TravelBoostConfig: Mode AfterBurner; the player controller's constructor gives ChargeDuration 0 and bHoldButton false,
    so a press switches it on or off at once.
    - x5.5, the throttle held full, angular acceleration x0.5, no booster needed.
    - Allowed only where `Navigation.TravelBoostAllowed`: no hostiles, not jumping, not interstellar, no time extender,
      not on the autopilot.
    - It ends on: a second press, the brake, a drift, the regular boost's key (inferred), leaving the allowed state, or
      slowing below x4.4 after reaching x5 (TravelBoostCancel / BreakSpeedMultiplier).
    - No controller default: Chorus's stick press and Y are taken here.
  - **Touch:** `Frame.chorus`. The column's pill holds the drift (`TouchControls.DriftHeld` ->
    `ShipController.SetTouchFree`'s drift), and up / down are hidden.
  - **Set Flight Model node:** offers `ChorusFlight`, added at the end of `EventFlightModel`, since graphs store the
    number.
  - **Boost and dash defaults:** read from the constructors. FBoostCfg's Cooldown is 0, so the boost has no cooldown.
    FDashCfg's Speed is 7000 cm/s: Chorus's normal dash is half the top speed sideways, 0.25 s, with 0.15 s in and
    0.75 s out.
  - **Dash:** `FlightModel.ChorusDash`, replacing the original's manoeuvre in Chorus flight (`ShipController.RequestDodge`).
    - A sideways move of its own on top of the velocity, which it doesn't touch: half the top speed, reached in 0.15 s,
      held to 0.25 s, eased out over 0.75 s (27.5 m at the remake's 100 m/s).
    - A press within the last 0.2 s of a running dash is buffered (BufferTriggerWhenIdle) and follows at once.
    - Not ported: the protected phase, the perfect dodge's slow motion, the lateral damping x1.5.
    - `FlightModel.Dashing` plays the ship's `dodge` sound.
- **Free flight on touch** (remake, 2026-11-06, the user's request: there was no way to strafe on a phone; `TouchControlsFreeFlight`,
  `Frame.freeFlight`, `ShipController.TouchFree` / `SetTouchFree`): with the free flight style and touch input (not tilt)
  the touch controls take a layout after the controller's, as EVERSPACE 2 has no touch version: the stick thrusts (up /
  down) and strafes (left / right), linear, its double tap still levelling out; the empty screen aims, a floating stick
  whose centre is where the finger went down (offset over `AimRadius` 140 panel units, a 10 unit dead zone, linear like
  ES2's mouse virtual joystick: it keeps turning while held off centre; a faint ring and dot, `.touch-aim-ring`); the held
  fire button aims too by the thumb's offset (a 26 unit dead zone so a plain press doesn't turn), so one thumb shoots
  and aims; a column right of the stick's touch area: the dampeners pill (amber while on, `ToggleDampeners`), up and
  down held (`UpDown`); the boost button is held (`BoostHeld`, a press of its own for `Settings.BoostToggle`); a quick
  sideways flick still dodges, released within 250 ms (`FreeDodgeSeconds`: the original's 600 ms took aiming drags for
  dodges); free look's drag orbits as before. No throttle drag and no roll buttons: auto-roll is always on there
  (`Model.AutoRoll = Settings.AutoRoll || TouchFree`, as ES2 turns it on for a controller). The flight HUD hands the
  stick, up / down and boost to `SetTouchFree` (added to the bindings' axes in `StepFree`) and the aim to `SetSteer`,
  and clears them wherever it clears the steering (death, cutscenes, docked). The option's help adds a touch sentence on
  a touch device (`flightStyleTouchHelp`, 13 languages). Tests `TouchFreeFlightTests` (the aim's dead zone, linear
  growth, clamp, axes). Not yet played on a device.
- **Auto-roll** (remake, 2026-11-02, Options > Controls "Auto-roll to the horizon (free flight)", `Settings.AutoRoll`, off by
  default; `FlightModel.AutoRoll` / `AutoRollInput`, after EVERSPACE 2's `UShipMovementComponent::GenerateAutoRollInput`,
  decompiled, with the numbers from the component's constructor named by the SDK dump's field layout: `MaxAutoRollInput`
  0.15, `RollAngleThreshold` 15 deg, `RollAngleTolerance` 3 deg, `PitchAngleThreshold` 81 deg, `PitchInputThreshold` 0.9,
  `EaseInTime` 2 s; ES2 turns it on per input device, a controller yes, keyboard and mouse no): in free flight, with no roll
  held and no level-out running, the ship rolls itself toward the horizon with a roll input of at most 0.15 (a fifteenth of
  the top roll rate, 19 deg/s at handling 100) once it leans past 15 deg, until it is within 3 deg; the input shrinks with
  the lean below 15 deg; after the nose passes 81 deg or a pitch input beyond 0.9 it is held back and eases in again over
  2 s (ES2's timer reset to `EaseInTime` on either). The decompiled routine's vector part didn't survive Ghidra (its matrix
  math), so the bank is measured as `AutoLevelRoll` does (the right wing's drop against the horizon). The original flight
  keeps its level-out. Tests `FreeFlightTests` (a 40 deg bank levelled within 3 deg, never faster than 0.15 of the roll
  rate; off by default; the ease-in after a pitch).
- **ES2 travel-mode flames** (2026-11-02): `EngineFlame.Travel` = the player's `FlightModel.CruiseVisual` into the flame
  shader's `_Travel` (EVERSPACE 2's TravelMode custom primitive data 21: the flame 1 + 4 x longer and in `_TravelColor`,
  lit whatever the thrust), so an ES2 kit's flames cruise as in ES2 (the cruise drive, the fast-forward cruise). The
  cruise's wider view was already the boost's (`ChaseCamera`: `BoostVisualPercent` includes `CruiseVisual`).
- **ES2 contrails** (2026-11-02, `Modding.Es2Contrails`, mounts of `slotType` 6 from the ES2 importer's `SKT_Contrail`
  sockets): after `BP_ShipBase`'s `InitializeContrails` / `UpdateContrails` (P_Vehicle_Contrail attached at each socket with
  its scale) and the emitter and material read out of the export and the shader dump (`es2_re/out/M_Vehicle_Contrail`):
  opacity = the eased boost (`EngineFlame.Boost`, ES2's `EngineVFXBoostCurrent`) x MapRangeClamped(forward . velocity^, 0.7,
  1, 0, 1) x min(socket scale, 1); a ribbon of particles born 50/s at the socket, staying where born, 80 cm wide (x the
  scale), white, alpha 0.5 x the opacity, living the opacity in seconds (0.01 at least); the material (`GoF2/ModEs2Particle`
  kind 5) fades it along and across (b / (1 + 3 (1 - b)), (a / (1 + 8 (1 - a)))^2), hides it within 24 cm of the camera
  fading in over 20 m, and bars it (T_Pattern_Barcode_002 in ES2, the flame noise thresholded here). ES2 lights the ribbon
  (volumetric per-vertex translucency); the remake's unlit blend takes a light grey (`Es2Contrails.Colour`, by eye). On every
  ship with such mounts (NPCs too, as in ES2); `"es2Engine": { "contrails": false }` is ES2's `ContrailsEnabled`. Tests
  `Es2ShipEffectsTests` (opacity, scale cap, life).
- **ES2 headlights** (2026-11-02, `Flight.Headlights` on the player's ship, `Modding.Es2Headlights` on a mod ship's
  `slotType` 7 mounts from `SKT_HeadLight`; Options > Controls "Headlights on / off", L, `GameControls.Headlights`;
  `Settings.Headlights`, on by default as ES2's `bHeadlightsEnabled`): after `BP_Ship_Player`'s `HeadLight` (a spot light
  inner 20 / outer 22 deg, reach 50 000 cm, falloff exponent 4, IES Star_Burst4, at X = the bounds' sphere radius, Z = -the
  box extent: ahead of the nose, at the bottom) and `UpdateHeadLightBounce` (VFX quality 3+: a point light at the line
  trace's hit along the headlight, soft source radius eased 4/s to sqrt((d / cos 22)^2 - d^2), reach 4 x that, position
  eased 4/s, intensity eased 2/s to `CalculateLightIntensityFalloff(reach, 10, exponent 2)`, 4/s to 0 with no hit), and
  `BP_PawnBase`'s `VFX_UpdateHeadlights` (a `BP_PawnHeadlight` child actor per `SKT_HeadLight` socket: a screen-sized lens
  flare P_LensFlare_001 at Intensity = HeadlightsIntensity 1 / the socket count, a spot light that lights nothing; the
  toggle sets the pawn meshes' "Headlight" material scalar). Here: the spot light's cone and reach (x the kit's scale), URP
  intensities as tunables (`Headlights.Intensity` 3000, `BounceGain` 40: set headless, not matched by eye yet), the bounce
  ray against the hull colliders (`HullCollision.HullMask`; the asteroids' cubes have none), the falloff as Unreal's radial
  attenuation base x (1 - (d / reach)^2)^exponent (the LIB blueprint isn't dumped), flares as `GoF2/ModEs2Particle` kind 6
  (a fixed share 0.02 of the screen height) and the "Headlight" materials' emission off through property blocks. Off
  while docked and once dead. Tests `Es2ShipEffectsTests` (cone radius, falloff, InterpTo, the flare share, the defaults),
  `GameControlsTests` (43 rows).
- **ES2 collision damage** (2026-11-02, Options > Gameplay "Collision damage", `Settings.CollisionDamage`, off by default;
  `PlayerCollision.CollisionDamage` / `Ram`): after `BP_CollisionDamageComponent`'s hit graph (on every ES2 ship; the
  player's `CollisionDamageFactor` attribute 1): strength = |NormalImpulse| / mass / DamagePercentageDivisor 50 000 (the
  speed lost into the surface, cm/s, over 50 000); from MinDamagePercent 0.01 (5 m/s) and outside the 0.5 s
  GracePeriodDuration: damage = strength^1.5 x the ship's MaxHitpoints x DamageMultiplier 1 x the factor, dealt as a point hit
  (Kinetic half, Energy third); the camera shake scaled by strength x 10 and the scraping sound by strength / 0.02 aren't
  taken (the remake keeps the original's knock). Here the speed into the surface is the ship's velocity (free flight's own,
  the original's along the nose) against the push-out normal of a landmark's volume or a hull, or toward an asteroid's
  centre (which then costs this instead of the original's 20 and is still destroyed), and the maximum is the hull's and
  the armour's; 3 % of it at 50 m/s, a quarter at 200 m/s, all at 500 m/s. Tests `Es2ShipEffectsTests` (the threshold, the
  exponent, the full hull at strength 1).
- **ES2 boost feel** (2026-11-02; decompiled `UShipMovementComponent::StartBoosting` / `StopBoosting` / `TickComponent` /
  `ChangeBoostEnergy`, `AESPawn::StartBoosting`, `AESPlayerController::InputStartBoosting` / `InputStopBoosting`,
  `UESGameUserSettings::GetBoostAsToggle`, in `es2_re/ghidra/boost.c` / `boost2.c`): a boost on an empty pool is refused
  silently (StartBoosting returns when the energy is at 0, bUseEnergyForBoost and BoostEnergyConsumption > 0); the boost
  that runs dry is stopped by the tick, its energy set to 0, and `TryToBoostWithEnergyDepletedSound` plays (the remake:
  `FlightModel.BoostRanDry` the frame the pool empties, `PlayerEngine` plays a mod ship's "boostDepleted" sound beside
  `boostStop`; the ES2 importer writes ES2's cue as it). The boost-as-toggle setting (per device in ES2: a press while
  boosting stops, else starts): Options > Controls "Boost is a toggle (free flight)", `Settings.BoostToggle`, off by
  default; `ShipController.BoostInput` latches a press only when `FlightModel.CanStartBoost`, and a boost that ran dry
  unlatches. Not taken: `BoostRechargeDelay` (the timer StopBoosting sets before the regeneration resumes: no nonzero
  default found in the blueprint or the constructor dump, the remake refills at once). The "momentum on boost stop" of the
  candidate list is a legendary thruster's buildup condition (`BP_Condition_Buildup_Momentum`), an item perk, not flight.
  Landing gear: ES2's ships have none (no gear assets or animations; the landing dust is `Es2Dock`'s already).

## View aim

- **View aim** (remake, 2026-12-09, the user's request; `FlightStyles.ViewAim` = 3, the "Flight style" option's fourth
  choice, `"viewaim"` in mods / session rules): the original's flight (`FlightModel.Step`, not `IsFree`) with the mouse
  moving a direction in the world, `ShipController.ViewAimDirection`, drawn as a light blue circle (`.view-aim`,
  `FlightHud.UpdateViewAim`); the ship turns its nose onto it.
  A pixel of mouse moves the circle about a pixel (the camera's vertical FOV / screen height, x `MouseSensitivity`), about
  the camera's up / right. No limit (the user's request 2026-12-09; a frame's move at most `MaxFlickDeg`
  90, else it wraps). The circle is fixed in the middle of the screen (the user's choice 2026-12-10, after trying a
  projected circle with the camera on the ship): the camera looks along the aim (`ChaseCamera.PlaceViewAim`: from behind
  the ship at the chase offset, its up following the ship's slowly; the cockpit view turns the seat's view to it), and the
  crosshair crosses the screen to the circle. The turret view too: the mouse moves the same aim (`ShipController` reads it
  while steering is locked, docked at an object as well, the ship flying straight), `PlayerTurret` turns the turret onto it
  at its own rate (`TurretCore.StepToward`, as a co-op gunner) and its camera anchor looks along it (the follow's look
  replaced by the aim); keys or a stick turn the turret as before and bring the aim along. Steering
  (`Flight.ViewAim.Axis`, plain C#, `ViewAimTests`): per axis the rate that still stops on the aim, sqrt(2 a e x 0.6)
  (a = the model's ramp, `FlightModel.TurnRampDegPerMs2`), held to the top rate (`TopTurnDegPerMs`) and close in to
  e / 140 ms, over the top rate is the stick; the invert options don't apply to it (they would turn it away), the mouse's
  own move takes them. Only while the mouse steers (`FlightHud.UpdateMouseSteering`'s cursor capture, M frees it); keys or a
  stick steer over it and bring the aim along with the nose; centred on the nose on the autopilot, in menus and free look;
  the Liberator, a co-op gunner's seat, a story's hold (steering locked outside the turret view) and other computer
  control keep the original's mouse (the Liberator didn't steer before, the user's report 2026-12-13). The view-aim
  camera swings round a point that trails the ship with the follow's own easing (`ChaseCamera.PlaceViewAim`,
  `viewAimTrail`): at speed it falls behind as the standard view does, so a big hull shows whole (placed rigidly at the
  offset it filled the bottom of the screen, the same report); the swing round the ship stays immediate. Key layout (`GameControls.ViewAimDefaults`,
  overrides in `controls_bindings_viewaim`): the original's with W / S on the throttle (0..100 % at
  `throttleChangePerSecond` 0.8 / s x `ViewAimThrottleFactor` 2 = 1.6 / s; no brake key) and the boost on L-Shift. The
  circle: 2 px at rgba(110, 170, 196, 0.45), the HUD frames' steel blue, see-through.
