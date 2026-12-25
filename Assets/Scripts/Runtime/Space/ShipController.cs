// ShipController.cs
// Drives a ship transform with FlightModel. Put it on the ship root; put the visible mesh in a
// child object and assign it to 'visualModel' to get the original's cosmetic banking.
//
// Input: Input System package only (no legacy Input Manager). The four actions below are serialized
// on the component, so bindings can be edited/rebound in the Inspector. Defaults:
//   Steer         WASD / arrow keys / gamepad left stick
//   Throttle      E = up, Q = down / gamepad right bumper = up, left bumper = down (the triggers fire,
//                 WeaponSystem)
//   Boost         Space / gamepad south button (A / Cross)
//   AlignHorizon  R / gamepad north button (Y / Triangle)
// Touch or your own UI: call SetSteer()/SetThrottle()/Boost(); the stronger of the external steer and the
// built-in actions wins, so both can be used at the same time (FlightHud's touch stick does this).
// Remake: free flight (Settings.FlightStyle, after EVERSPACE 2; FlightModel.StepFree) with the keyboard / mouse or a
// controller: GameControls' Thrust / Strafe / Hover / Roll held, the stick or the mouse's virtual joystick aims, the boost
// held, Dampeners toggles the inertial dampeners. On touch (remake) the touch controls' free-flight layout: SetTouchFree's
// move / up-down / boost and SetSteer's aim. Tilt and VR keep the original style; so do the autopilot, the
// launch / arrival camera, the turret view, the dodge and computer control, which hand the ship back where they left it.

using GoF2Remake.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GoF2Remake.Flight
{
    [DisallowMultipleComponent]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class ShipController : MonoBehaviour
    {
        /// <summary>Free flight's inertial dampeners (the Dampeners key toggles them; on at every start, like EVERSPACE 2's
        /// default; kept between levels).</summary>
        public static bool Dampeners { get; private set; } = true;
        /// <summary>The dampeners were toggled (on / off): the HUD says so.</summary>
        public static event System.Action<bool> DampenersChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Dampeners = true; DampenersChanged = null; }

        /// <summary>Free flight is in use for this ship now: the style (the option, or a mod's / an event's), the player's own input (keyboard / mouse, a
        /// controller or, remake, the touch controls' free-flight layout; tilt and VR keep the original style).</summary>
        public bool FreeFlightActive => Data.FlightStyles.IsFree(Data.FlightStyles.Current) && useBuiltInInput && !tiltMode
                                        && !Data.VrFlags.Enabled;
        /// <summary>Remake (2026-11-11): Chorus flight (FlightStyles.Chorus) is in use: free flight's path, FlightModel.StepChorus.</summary>
        public bool ChorusFlightActive => FreeFlightActive && Data.FlightStyles.Current == Data.FlightStyles.Chorus;
        /// <summary>Remake: view aim (FlightStyles.ViewAim) is the style for this ship: the original's flight, the mouse moves
        /// ViewAimDirection and the ship turns its nose onto it (ViewAim). Only with the mouse steering (FlightHud captures
        /// the cursor); keys, a controller and touch steer it as the original.</summary>
        public bool ViewAimStyle => Data.FlightStyles.Current == Data.FlightStyles.ViewAim && useBuiltInInput && !tiltMode
                                     && !Data.VrFlags.Enabled;
        public bool MouseAimStyle => Data.Settings.MouseAim && useBuiltInInput && !tiltMode && !Data.VrFlags.Enabled;
        bool EyeAimStyle => Data.Settings.VrAimWithEyes && useBuiltInInput && !tiltMode && Data.VrFlags.Enabled
                            && Data.VrFlags.GazeTracked;
        public bool MouseAimActive => ViewAimActive && MouseAimStyle && !steeringLocked;
        /// <summary>The main guns fire at the crosshair (or mouse aim's reticle) instead of along the nose, within
        /// Settings.MouseGunReachDegrees: mouse aim, and EVERSPACE 2's Free flight under mouse steering.</summary>
        public bool GunsFollowCrosshair => MouseAimActive || (MouseCrosshairActive && FreeFlightActive);
        public Vector3 GunAimDirection => ViewAimActive ? ViewAimDirection : transform.forward;
        public Quaternion GunAimRotation => GunAimRotationAt(0f);
        /// <summary>Where the main guns fire. GunsFollowCrosshair: at the point under the crosshair 'meters' off (0 = the crosshair's
        /// distance; the locked ship's, so the shots cross it where that ship is), within MouseGunReachDegrees.</summary>
        public Quaternion GunAimRotationAt(float meters)
        {
            if (GunsFollowCrosshair)
            {
                var from = ChaseCamera.AimOrigin(transform);
                return ViewAim.GunRotation(transform.rotation, CrosshairAimPoint(Camera.main, from, meters) - from, Data.Settings.MouseGunReachDegrees);
            }
            var d = GunAimDirection;
            return Vector3.Angle(transform.forward, d) <= Data.Settings.EyeAimConeDegrees
                ? Quaternion.LookRotation(d, transform.up) : transform.rotation;
        }
        /// <summary>View aim steers this frame (the style, the mouse captured, the ship the player's to fly).</summary>
        public bool ViewAimActive { get; private set; }
        /// <summary>View aim: the world direction the mouse points (the HUD's blue circle); the ship's forward while unused.</summary>
        public Vector3 ViewAimDirection { get; private set; } = Vector3.forward;
        bool viewAimValid;
        /// <summary>View aim: W / S move the throttle this much faster than the original's keys (the user's request: x2, 2026-12-10).</summary>
        public const float ViewAimThrottleFactor = 2f;

        /// <summary>View aim back onto the nose (keys steered, the autopilot flew, a menu held the controls).</summary>
        public void ResetViewAim() => ResetViewAim(transform.forward);

        /// <summary>View aim: the point in the middle of the screen at the crosshair's distance (Modding.ModShipView
        /// .CrosshairMeters, as FlightHud projects the crosshair) from 'from', along the aim from the camera: what the nose
        /// or the turret's gun turns to, so its crosshair lands in the circle.</summary>
        public Vector3 ViewAimPoint(Camera cam, Vector3 from, float meters = 0f)
        {
            float d = meters > 0f ? meters : Modding.ModShipView.CrosshairMeters;
            return cam == null ? from + ViewAimDirection * d : PointAlong(cam.transform.position, ViewAimDirection, from, d);
        }

        /// <summary>The point under the crosshair (mouse steering's or mouse aim's) 'meters' from 'from' (0 = the crosshair's
        /// distance).</summary>
        public Vector3 CrosshairAimPoint(Camera cam, Vector3 from, float meters = 0f)
        {
            if (cam == null || !MouseCrosshairActive) return ViewAimPoint(cam, from, meters);
            var ray = cam.ScreenPointToRay(cam.pixelRect.center + MouseOffset);
            return PointAlong(cam.transform.position, ray.direction, from, meters > 0f ? meters : Modding.ModShipView.CrosshairMeters);
        }

        /// <summary>The ray from the camera at 'c' along 'dir', to where it is 'd' from 'from'.</summary>
        static Vector3 PointAlong(Vector3 c, Vector3 dir, Vector3 from, float d)
        {
            var o = c - from;
            float b = Vector3.Dot(o, dir), disc = b * b - (o.sqrMagnitude - d * d);
            float t = disc > 0f ? -b + Mathf.Sqrt(disc) : d;
            return c + dir * Mathf.Max(t, 0f);
        }

        /// <summary>View aim onto 'direction' (the turret view: where the turret's gun points as it opens).</summary>
        public void ResetViewAim(Vector3 direction)
        {
            ViewAimDirection = direction.sqrMagnitude > 1e-8f ? direction.normalized : transform.forward;
            viewAimValid = true;
        }
        /// <summary>Free flight on the touch controls (TouchControlsFreeFlight): the stick moves, a drag aims, no roll input, so
        /// EVERSPACE 2's auto-roll is on (ES2 turns it on per device, a controller yes).</summary>
        public bool TouchFree => FreeFlightActive && UI.InputMode.Current == UI.InputKind.Touch;

        Vector2 touchMove;
        float touchHover;
        bool touchBoost, touchBoostWas, touchDrift;
        /// <summary>The touch controls' free-flight input (FlightHud): the stick's thrust (y) and strafe (x), up / down, the boost
        /// button held. Added to the bindings' axes in StepFree; zero when touch isn't in use.</summary>
        public void SetTouchFree(Vector2 move, float hover, bool boost, bool drift = false)
        {
            touchDrift = drift;   // Chorus flight: the touch column's drift pill
            touchMove = Vector2.ClampMagnitude(move, 1f);
            touchHover = Mathf.Clamp(hover, -1f, 1f);
            touchBoost = boost;
        }

        /// <summary>Free flight's dampeners switched (the Dampeners binding, the touch controls' button).</summary>
        public void ToggleDampeners()
        {
            Dampeners = !Dampeners;
            DampenersChanged?.Invoke(Dampeners);
        }

        [Header("Ship")]
        public FlightStats stats = new FlightStats();

        [Tooltip("Meters per GoF unit. Base speed is 2000 GoF units/s, weapon ranges are ~2000-4000 units.")]
        public float metersPerUnit = 0.05f;

        [Range(0f, 2.2f)] public float sensitivity = 1.0f;

        [Header("Input")]
        [UnityEngine.Serialization.FormerlySerializedAs("useLegacyInput")]
        public bool useBuiltInInput = true;
        public bool invertPitch = false;
        public bool invertYaw = false;
        public float throttleChangePerSecond = 0.8f;

        // The controls are GameControls' (rebindable): Steer, Throttle, Brake, Boost, LevelOut, Roll (remake: manual roll, the
        // PC version's "Turn left / right"; the phone original only auto-levels), DodgeLeft / DodgeRight.
        [Tooltip("Manual roll at full input (remake, not a recovered constant).")]
        public float rollDegreesPerSecond = 90f;
        float touchRoll;

        /// <summary>The touch HUD's roll (the Level button slid sideways): -1 left .. 1 right.</summary>
        public void SetRoll(float roll) => touchRoll = Mathf.Clamp(roll, -1f, 1f);

        [Header("Visual banking (cosmetic only)")]
        public Transform visualModel;
        [Tooltip("Free flight only: degrees of model roll per unit of H while yawing (tuned by eye). The original style banks from the turn rates (UpdateVisualBank).")]
        public float bankDegreesPerH = 1.2f;
        public float pitchTiltDegreesPerH = 0.4f;
        public float bankSmoothing = 6f;

        [Header("Weight (remake debug: the hulls the player can't normally fly, PlayerHull.ApplyMass)")]
        [Tooltip("0 = an ordinary ship (the original's handling) .. 1 = the largest capital ships: FlightModel.Mass, plus a slower " +
                 "roll, dodge, autopilot turn and banking here, a heavier chase camera and a deeper engine.")]
        [Range(0f, 1f)] public float mass;
        [Tooltip("The normal chase distance / this hull's fitted one (PlayerHull.ApplyMass; 1 for an ordinary ship): the engine " +
                 "sound's distance is scaled by it, so a capital ship's engines, km from its camera, sound as near as a fighter's.")]
        public float engineEarScale = 1f;

        public FlightModel Model { get; private set; } = new FlightModel();
        /// <summary>The dodge (PlayerEgo::updateManeuver).</summary>
        public Maneuver Maneuver { get; } = new Maneuver();
        /// <summary>Every dodge request (PlayerEgo::initManeuver), also one ignored while a dodge runs: the volatile goods' +0.17.</summary>
        public event System.Action DodgeRequested;
        /// <summary>The dodge's sideways move this frame (world, metres; zero otherwise): the chase camera takes back 90 %.</summary>
        public Vector3 ManeuverSlide { get; private set; }
        /// <summary>This frame's strafe move (world, metres): the chase camera moves with it (TargetFollowCamera::translateNoUpdate).</summary>
        public Vector3 StrafeSlide { get; private set; }

        /// <summary>An autopilot moves the ship (asteroid docking, PlayerEgo+0x145): no input, no flight model step and
        /// no cosmetic banking; it reports its speed through ExternalSpeedMetersPerSecond.</summary>
        [System.NonSerialized] public bool externalControl;
        /// <summary>Remake: under externalControl the stick's left / right (and the roll keys) still roll the ship about its
        /// nose, nothing else: the Khador Drive's jump scene (SystemJump), where the original let the player bank the ship, and
        /// the camera with it, while the scene moves it along its path, facing the jump.</summary>
        [System.NonSerialized] public bool turnOnly;
        /// <summary>The death tumble owns the model's rotation (PlayerHealth): no levelling of the bank meanwhile.</summary>
        [System.NonSerialized] public bool modelTumbling;
        /// <summary>The turret view / the Liberator: the ship flies straight on its throttle (no steering, auto-level on);
        /// the stick goes to <see cref="SteerInput"/> instead.</summary>
        [System.NonSerialized] public bool steeringLocked;
        /// <summary>The stick this frame (keys, stick, touch), also while steering is locked.</summary>
        public Vector2 SteerInput { get; private set; }
        [System.NonSerialized] public float ExternalSpeedMetersPerSecond;
        /// <summary>A docking script turns the model itself (the asteroid landing's pitch-up): the levelling leaves it alone.</summary>
        [System.NonSerialized] public bool modelHeld;

        /// <summary>Autopilot (PlayerEgo::setAutoPilot): the world position to fly to, re-read every frame; null = off.
        /// The stick is ignored; throttle, boost and the flight model's speed still apply (autopilot_travel.md 3.3).</summary>
        [System.NonSerialized] public System.Func<Vector3> autopilotTarget;

        /// <summary>Speed this frame in m/s (after world scaling).</summary>
        public float SpeedMetersPerSecond { get; private set; }
        /// <summary>Modified: the ship's own clock factor (1 = normal): a mod jump drive's failure slows its flight and turns.</summary>
        [System.NonSerialized] public float impairment = 1f;

        Vector2 externalSteer;
        float bankAngle, tiltAngle;
        bool autopilotBanking;

        void Awake() => ApplyStats();

        /// <summary>Call after changing 'stats' at runtime (new ship, new equipment, cargo change).</summary>
        public void ApplyStats()
        {
            Model.Configure(stats);
            Model.Sensitivity = sensitivity;
        }

        /// <summary>LevelScript's start sequence (the launch / arrival camera): the player's input is ignored.</summary>
        [System.NonSerialized] public bool inputLocked;

        public void SetSteer(Vector2 steer) => externalSteer = Vector2.ClampMagnitude(steer, 1f);

        /// <summary>MGame::maneuverTouchEnd -> PlayerEgo::initManeuver: 1 = dodge left, 2 = right. Refused while the ship
        /// isn't the player's to fly (launch camera, autopilot docking, turret view, cinematics).</summary>
        public bool RequestDodge(int type)
        {
            if (inputLocked || externalControl || steeringLocked || Navigation.InputHalted) return false;
            DodgeRequested?.Invoke();
            // Chorus flight: Chorus's dash (FlightModel.ChorusDash) instead of the original's manoeuvre.
            if (Model.ChorusFlight) return Model.ChorusDash(type == 1 ? -1 : 1);
            return Maneuver.Start(type);
        }
        public void SetThrottle(float t) => Model.SetThrottle(t);
        float lastLever;   // the throttle lever's last position (remake, HOTAS)
        public void Boost() => Model.Boost();

        /// <summary>Remake (Chorus's Rite of the Star, PlayerDevices): while above 0 the ship flies straight on at this speed
        /// (m/s) whatever its throttle, boost or drift, turning at most DriveTurnDegS (both flight styles); its own speed is
        /// left as it was for after.</summary>
        [System.NonSerialized] public float DriveMs, DriveTurnDegS;

        /// <summary>A turn of 'pitch' / 'yaw' degrees this frame held to 'maxDeg' (their combined size, the direction kept).</summary>
        public static void CapTurn(ref float pitch, ref float yaw, float maxDeg)
        {
            float m = Mathf.Sqrt(pitch * pitch + yaw * yaw);
            if (m <= maxDeg || m < 1e-6f) return;
            float k = maxDeg / m;
            pitch *= k; yaw *= k;
        }

        float webMs, webFactor = 1f;
        System.Func<bool> webbed;
        void OnDestroy() { if (webbed != null) GoF2Remake.Flight.PlayerDebuffs.Unregister(webbed); }
        /// <summary>Remake mods: a webber drone's slow on the ship's moves (NpcRoles.WebSpeedFactor while it lasts), 1 = none.</summary>
        public float WebFactor => webMs > 0f ? webFactor : 1f;

        bool boostLatched;
        /// <summary>Free flight's boost input: the key held, or with Settings.BoostToggle a press to start and a press to stop
        /// (EVERSPACE 2's AESPlayerController::InputStartBoosting with GetBoostAsToggle: a press while boosting stops it, else it
        /// starts one; its StartBoosting returns silently on an empty pool, so a press then latches nothing). A boost that ran
        /// dry unlatches (a fresh press starts the next).</summary>
        bool BoostInput(bool live)
        {
            // The touch boost button (SetTouchFree): held like the key, its press an edge of its own.
            bool touchPressed = touchBoost && !touchBoostWas;
            touchBoostWas = touchBoost;
            if (!Data.Settings.BoostToggle) { boostLatched = false; return live && (GameControls.Boost.IsPressed() || touchBoost); }
            if (Model.BoostRanDry || !live) boostLatched = false;
            if (live && (GameControls.Boost.WasPressedThisFrame() || touchPressed)) boostLatched = boostLatched ? false : Model.CanStartBoost;
            return boostLatched;
        }
        public void AlignToHorizon() => Model.AlignToHorizon();

        /// <summary>The accelerometer steers (FlightHud): the tilt sensitivity and pitch factors apply.</summary>
        [System.NonSerialized] public bool tiltMode;
        FreeLookCamera freeLook;

        /// <summary>PlayerEgo::update with Globals::mouseCursorActivated (FlightHud sets it: the option, the keyboard and mouse
        /// in use, nothing on screen): the mouse moves the crosshair, clamped to +-0.7 of half the screen, and the offset /
        /// that limit steers like a stick (left / right / up / down); the ramp divisor is a fixed 12 (the sensitivity option
        /// doesn't apply). Remake: the mouse's movement at Settings.MouseSensitivity.</summary>
        [System.NonSerialized] public bool mouseSteering;
        /// <summary>The crosshair's offset from the screen centre (screen pixels, x right, y up).</summary>
        public Vector2 MouseOffset { get; private set; }

        /// <summary>The mouse carries the crosshair itself (PlayerEgo::update writes crosshairPos = the screen centre + the
        /// offset, and Radar::draw centres its lock boxes on it): Original flight under mouse steering, and Free flight, where
        /// the guns follow it too (EVERSPACE 2, GunsFollowCrosshair). Chorus flight
        /// has its virtual joystick with a dot, mouse aim its own reticle; on the autopilot, under computer control and
        /// in the turret view the crosshair stays on the nose or the gun.</summary>
        public bool MouseCrosshairActive => mouseSteering && useBuiltInInput && !tiltMode && !Data.VrFlags.Enabled && !ChorusFlightActive
                                            && !MouseAimStyle && !ViewAimStyle && autopilotTarget == null && !steeringLocked
                                            && !externalControl && !inputLocked;

        /// <summary>What the player points at: under the mouse while it carries the crosshair (Original flight's guns keep
        /// firing along the nose, crosshairShootPos), under mouse aim's reticle (the guns fire there), else 'nose' (the caller's point on the
        /// ship's aim line). The lock boxes centre on it.</summary>
        public Vector3 CrosshairWorldPoint(Camera cam, Vector3 nose) =>
            cam == null ? nose
            : MouseCrosshairActive ? MouseCrosshairPoint(cam, MouseOffset, Modding.ModShipView.CrosshairMeters)
            : MouseAimActive ? ViewAimPoint(cam, ChaseCamera.AimOrigin(transform)) : nose;

        internal static Vector3 MouseCrosshairPoint(Camera cam, Vector2 offset, float meters)
        {
            var c = cam.pixelRect.center;
            return cam.ScreenToWorldPoint(new Vector3(c.x + offset.x, c.y + offset.y, meters));
        }

        /// <summary>Mouse steering's virtual stick back to the centre (the Liberator starts and ends straight).</summary>
        public void CenterMouse() => MouseOffset = Vector2.zero;
        /// <summary>Remake: the mouse offset is inside the steering dead zone (Settings.MouseDeadzone): no turning.</summary>
        public bool MouseInDeadzone { get; private set; } = true;

        /// <summary>Free flight: the mouse's virtual joystick radius, of the screen height (full deflection at its edge):
        /// EVERSPACE 2's measured ~0.51 (the turn rate grows linearly with the reticle's offset, 0.229 deg/s per px at 1080p,
        /// 125 deg/s at ~546 px).</summary>
        public const float StickRadius = 0.5f;

        Vector2 ReadMouseSteer()
        {
            var mouse = Mouse.current;
            ViewAimActive = false;
            if (EyeAimStyle && !steeringLocked && Data.VrFlags.GazeTracked) return ReadAimDirection(Data.VrFlags.GazeRay.direction, Camera.main);
            if (!mouseSteering || mouse == null) { MouseOffset = Vector2.zero; MouseInDeadzone = true; viewAimValid = false; return Vector2.zero; }
            if (MouseAimStyle && !steeringLocked) return ReadMouseAim(mouse);
            if (Model.FreeFlight) return ReadVirtualStick(mouse);
            // View aim: the ship's flight, and the turret view (steering locked: the mouse moves the aim, PlayerTurret turns
            // the turret onto it), also docked at an object; not other computer control, nor the other locks (the Liberator,
            // a co-op gunner's seat, a story's hold), whose steering reads the original's mouse below (the user's report
            // 2026-12-13: the Liberator didn't steer).
            bool locked = steeringLocked && !PlayerTurret.ViewActive(gameObject);
            if (ViewAimStyle && !locked && (!externalControl || steeringLocked)) return ReadViewAim(mouse);
            viewAimValid = false;
            // Centred while the autopilot steers, as free flight's stick (#132: the offset kept adding up on the autopilot, the
            // HUD drew a steering dot that steered nothing, and the ship lurched when it handed back). Not while steering is
            // locked: the mouse aims the turret view or the Liberator then (SteerInput), the autopilot flying on (a player's
            // report: a Liberator fired on the autopilot couldn't be steered with the mouse).
            if (autopilotTarget != null && !steeringLocked) { MouseOffset = Vector2.zero; MouseInDeadzone = true; return Vector2.zero; }
            var lim = new Vector2(Screen.width * 0.5f * 0.7f, Screen.height * 0.5f * 0.7f);
            var o = MouseOffset + Data.Settings.MouseMove(mouse.delta.ReadValue());
            MouseOffset = new Vector2(Mathf.Clamp(o.x, -lim.x, lim.x), Mathf.Clamp(o.y, -lim.y, lim.y));
            var steer = new Vector2(MouseOffset.x / Mathf.Max(1f, lim.x), MouseOffset.y / Mathf.Max(1f, lim.y));
            // Remake: a round dead zone (in the same units as the screen's height, so it is a circle on screen), the rest
            // rescaled so the steering still starts at 0 at its edge and reaches full at the limit.
            float dz = Data.Settings.MouseDeadzone, m = new Vector2(MouseOffset.x / Mathf.Max(1f, lim.y), MouseOffset.y / Mathf.Max(1f, lim.y)).magnitude;
            MouseInDeadzone = m <= dz;
            if (MouseInDeadzone) return Vector2.zero;
            var scaled = steer * ((m - dz) / (1f - dz) / m);
            return new Vector2(Mathf.Clamp(scaled.x, -1f, 1f), Mathf.Clamp(scaled.y, -1f, 1f));
        }

        /// <summary>Free flight's mouse, EVERSPACE 2's virtual joystick (measured: the reticle stays where the mouse leaves
        /// it, the ship keeps turning at a rate by its offset): the mouse moves the reticle inside a circle round the centre,
        /// its offset beyond the dead zone (Settings.MouseDeadzone) is the stick's deflection. It holds still while free look
        /// turns the camera and is centred while the autopilot steers; while steering is locked it aims the Liberator or the
        /// turret view instead (SteerInput; it was centred then too, so the mouse never steered a Liberator in free flight).</summary>
        Vector2 ReadVirtualStick(Mouse mouse)
        {
            if (freeLook == null) freeLook = GetComponent<FreeLookCamera>();
            if (autopilotTarget != null && !steeringLocked) MouseOffset = Vector2.zero;
            else if (freeLook == null || !freeLook.FreeLookActive)
                MouseOffset = Vector2.ClampMagnitude(MouseOffset + Data.Settings.MouseMove(mouse.delta.ReadValue()), Screen.height * StickRadius);
            float m = MouseOffset.magnitude / Mathf.Max(1f, Screen.height * StickRadius), dz = Data.Settings.MouseDeadzone;
            MouseInDeadzone = m <= dz;
            if (MouseInDeadzone) return Vector2.zero;
            // A hard dead zone, not rescaled: beyond it the deflection is the whole offset over the radius (measured in
            // EVERSPACE 2: 0.229 deg/s per px of offset, through the centre, from the dead zone's edge on).
            return MouseOffset / Mathf.Max(1f, Screen.height * StickRadius);
        }

        /// <summary>View aim (FlightStyles.ViewAim): the mouse turns ViewAimDirection (a pixel of mouse moves the circle about
        /// a pixel on screen, at Settings.MouseSensitivity), and the stick that turns the nose onto it (ViewAim.Axis), in the
        /// stick's convention (x right, y up). No limit: the camera looks along the aim
        /// (ChaseCamera.PlaceViewAim), the circle fixed in the middle of the screen. Centred on the nose while the autopilot
        /// flies. In the turret view (steering locked) it only moves the aim: PlayerTurret turns the turret onto it.</summary>
        Vector2 ReadViewAim(Mouse mouse)
        {
            MouseOffset = Vector2.zero;   // no steering dot: the circle shows the aim (FlightHud.UpdateViewAim)
            MouseInDeadzone = true;
            if (!viewAimValid || (autopilotTarget != null && !steeringLocked)) ResetViewAim();
            if (autopilotTarget != null && !steeringLocked) return Vector2.zero;
            ViewAimActive = true;
            var cam = Camera.main;
            float vfov = cam != null ? cam.fieldOfView : 60f;
            const float maxDeg = 180f;
            float degPerPx = vfov / Mathf.Max(1f, Screen.height);
            var basis = cam != null ? cam.transform : transform;
            ViewAimDirection = ViewAim.Move(ViewAimDirection, Data.Settings.MouseMove(mouse.delta.ReadValue()), degPerPx,
                                              basis.up, basis.right, transform.forward, maxDeg);
            if (steeringLocked) return Vector2.zero;   // the turret view: the turret follows the aim, the ship flies straight
            // The nose goes to the screen's middle at the crosshair's distance (the camera's point along the aim), not
            // along the aim from the ship: the camera sits above and behind, and a nose parallel to its view puts the
            // crosshair that far below the circle (the user's report 2026-12-10: the crosshair settled under it).
            var to = ViewAimPoint(cam, ChaseCamera.AimOrigin(transform)) - ChaseCamera.AimOrigin(transform);
            // The aim's angles off the nose, then per axis the stick that brings the nose there without overshooting.
            var off = ViewAim.Offset(transform.rotation, to.sqrMagnitude > 1e-6f ? to.normalized : ViewAimDirection);
            float x = ViewAim.Axis(off.x, Model.TopTurnDegPerMs(false), Model.TurnRampDegPerMs2(false));
            float y = ViewAim.Axis(off.y, Model.TopTurnDegPerMs(true), Model.TurnRampDegPerMs2(true));
            return new Vector2(x, y);
        }

        Vector2 ReadMouseAim(Mouse mouse)
        {
            MouseOffset = Vector2.zero;
            MouseInDeadzone = true;
            if (!viewAimValid || (autopilotTarget != null && !steeringLocked)) ResetViewAim();
            if (autopilotTarget != null && !steeringLocked) return Vector2.zero;
            ViewAimActive = true;
            var cam = Camera.main;
            var basis = cam != null ? cam.transform : transform;
            float degPerPx = (cam != null ? cam.fieldOfView : 60f) / Mathf.Max(1f, Screen.height);
            ViewAimDirection = ViewAim.Move(ViewAimDirection, Data.Settings.MouseMove(mouse.delta.ReadValue()), degPerPx,
                                             basis.up, basis.right, transform.forward, 180f);
            return ReadAimDirection(ViewAimDirection, cam);
        }

        Vector2 ReadAimDirection(Vector3 direction, Camera cam)
        {
            ViewAimDirection = direction.sqrMagnitude > 1e-6f ? direction.normalized : transform.forward;
            ViewAimActive = true;
            var to = ViewAimPoint(cam, ChaseCamera.AimOrigin(transform)) - ChaseCamera.AimOrigin(transform);
            var aimPoint = to.sqrMagnitude > 1e-6f ? to.normalized : ViewAimDirection;
            if (Model.FreeFlight) return Model.AimInputForDirection(transform.rotation, aimPoint);
            var off = ViewAim.Offset(transform.rotation, aimPoint);
            return new Vector2(ViewAim.Axis(off.x, Model.TopTurnDegPerMs(false), Model.TurnRampDegPerMs2(false)),
                               ViewAim.Axis(off.y, Model.TopTurnDegPerMs(true), Model.TurnRampDegPerMs2(true)));
        }

        Target selfTarget;
        bool freeSettle;   // free flight brakes the fly-in's speed away (StepFree)
        Transform enginePartsModel;
        GameObject[] engineParts;
        bool enginePartsOff;

        /// <summary>Free flight with no forward thrust (FlightModel.EnginesOff): the model's player engine parts (the original
        /// ships' engine glow, a mod ship's glow discs) aren't drawn. Renderer.enabled, so the parts' active state (mining,
        /// cutscenes: AssembledObject.SetExhaust) and the cloak's forceRenderingOff (CloakGlow) stay theirs.</summary>
        void UpdateEngineParts()
        {
            if (visualModel != enginePartsModel)
            {
                enginePartsModel = visualModel;
                var assembled = visualModel != null ? visualModel.GetComponentInChildren<Visuals.AssembledObject>(true) : null;
                engineParts = assembled != null ? assembled.playerVariantParts : null;
                enginePartsOff = false;   // a new model's renderers start drawn
            }
            bool off = Model.EnginesOff;
            if (off == enginePartsOff || engineParts == null) return;
            enginePartsOff = off;
            foreach (var g in engineParts)
                if (g != null)
                    foreach (var r in g.GetComponentsInChildren<Renderer>(true))
                        if (!IsManoeuvringJet(r.transform)) r.enabled = !off;   // the jets fire without the main engines
        }

        static bool IsManoeuvringJet(Transform t)
        {
            for (; t != null; t = t.parent) if (t.name.StartsWith("engine_glow_thruster")) return true;
            return false;
        }

        static Vector3 AutopilotDirection(Vector3 forward, Vector3 right, Vector3 to) =>
            Vector3.Dot(forward, to) < -0.9999f ? (to + right * 0.02f).normalized : to;

        void Update()
        {
            ManeuverSlide = Vector3.zero;
            StrafeSlide = Vector3.zero;
            UpdateEngineParts();
            // Remake: a boost shakes off the homing missiles locked on this ship (Gun, Target.boosting).
            if (selfTarget == null)
            {
                selfTarget = GetComponent<Target>();
                // remake mods: a webber drone's hit slows the ship (NpcRoles): its moves x the factor for that long
                if (selfTarget != null) selfTarget.SlowBy = (ms, factor, noTurn) => { webFactor = webMs > 0f ? Mathf.Min(webFactor, factor) : factor; webMs = Mathf.Max(webMs, ms); };
                if (selfTarget != null && webbed == null)
                {
                    webbed = () => webMs > 0f;
                    GoF2Remake.Flight.PlayerDebuffs.Register(webbed, () => webMs = 0f);   // (a System Recovery Routine lifts it)
                }
            }
            if (webMs > 0f) webMs -= Time.deltaTime * 1000f;
            if (selfTarget != null)
            {
                selfTarget.boosting = Model.IsBoosting;
                // Remake mods (FlightBonus.lowSpeedResistance, EVERSPACE 2's low-speed damage reduction): the hits on this ship
                // x the model's factor (Target.Damage scales by damageFactor before the pools).
                selfTarget.damageFactor = Model.DamageTakenFactor;
            }
            // A mod or an event can switch the flight style in flight (Modding.ModFlight): its key layout follows.
            if (useBuiltInInput) GameControls.ApplyStyle();
            Model.TiltMode = tiltMode;
            Model.LevelPitch = Data.Settings.LevelPitch;
            Model.AutoRoll = Data.Settings.AutoRoll || TouchFree;   // remake: EVERSPACE 2's auto-roll in free flight (touch: always)
            Model.Mass = mass;
            // PlayerEgo::up / right with the mouse cursor: the ramp divisor is 12, i.e. (3.3 - sens) x 20 with sens 2.7.
            Model.Sensitivity = tiltMode ? Data.Settings.TiltSensitivity : mouseSteering ? 2.7f : sensitivity;
            // PlayerEgo::left / right / up / down on Extreme (+0x235): the live cargo load against Ship::getMaxLoad.
            if (stats != null && stats.cargoAffectsHandling) stats.cargoLoad = Data.Shop.CargoLoad();
            // Modified: x impairment (a mod jump drive's failure, SystemJump: the ship flies and turns at a tenth).
            float dtMs = Time.deltaTime * 1000f * TimeExtender.PlayerFactor * impairment;   // MGame+0x44: the player's dt
            Model.UpdateCruise(Navigation.Cruising, dtMs);   // remake, multiplayer: cruise looks like a boost
            if (externalControl)
            {
                ViewAimActive = false;   // computer control: the camera follows the ship (the docked turret view reads it again)
                // The turret view while docked at an object (PlayerTurret aims by SteerInput): the stick still reads.
                if (steeringLocked && useBuiltInInput && !inputLocked)
                {
                    var turretSteer = ReadInput();
                    if (externalSteer.sqrMagnitude > turretSteer.sqrMagnitude) turretSteer = externalSteer;
                    if (ViewAimStyle) ReadMouseSteer();   // view aim: the turret follows ViewAimDirection (PlayerTurret)
                    SteerInput = turretSteer;
                }
                Model.FreeFlight = FreeFlightActive;
                Model.ChorusFlight = ChorusFlightActive;
                Model.BoostHeld = Model.FreeFlight && BoostInput(useBuiltInInput && !inputLocked && !Navigation.InputHalted);
                Model.DriftHeld = false;
                Model.TravelBoostAllowed = false;
                Model.TickBoost(dtMs);   // PlayerEgo::update: the boost and its recharge run on (the mining approach boosts)
                SpeedMetersPerSecond = ExternalSpeedMetersPerSecond;
                Model.SyncFree(transform.forward, ExternalSpeedMetersPerSecond / 1000f / metersPerUnit);
                Maneuver.Cancel();
                if (turnOnly && useBuiltInInput && !inputLocked && !Navigation.InputHalted)
                {
                    // Remake (turnOnly): the ship only rolls about its nose, which stays on the scene's path: the stick's
                    // left / right and the roll keys (the scene moves the ship; the camera's drift follows the roll).
                    var s = ReadInput();
                    if (externalSteer.sqrMagnitude > s.sqrMagnitude) s = externalSteer;
                    var ms = ReadMouseSteer();
                    if (ms.sqrMagnitude > s.sqrMagnitude) s = ms;
                    SteerInput = s;
                    float roll = Mathf.Clamp((invertYaw ? -s.x : s.x) + GameControls.Roll.ReadValue<float>() + touchRoll, -1f, 1f);
                    if (Mathf.Abs(roll) > 0.01f)
                        transform.Rotate(0f, 0f, -roll * rollDegreesPerSecond * Model.RollScale * dtMs / 1000f, Space.Self);
                    if (!modelTumbling && !modelHeld) UpdateVisualBank(0f, 0f);
                    return;
                }
                if (!modelTumbling && !modelHeld) UpdateVisualBank(0f, 0f);   // computer controlled: no stick, the model's bank and tilt level out
                return;
            }
            Model.FreeFlight = FreeFlightActive;
            Model.ChorusFlight = ChorusFlightActive;
            if (useBuiltInInput && !inputLocked) ReadDodgeInput();
            if (Maneuver.Active && (inputLocked || steeringLocked)) Maneuver.Cancel();
            if (Maneuver.Active)
            {
                // PlayerEgo::updateManeuver instead of handleShip (also over the autopilot's steering).
                var rules = Model.Rules;   // a mod's dodge (FlightRules)
                Maneuver.durationMs = rules.dodgeDurationMs; Maneuver.slide = rules.dodgeSlide; Maneuver.turn = rules.dodgeTurn; Maneuver.bank = rules.dodgeBank;
                Maneuver.Step(dtMs, Model.Handling, out float slide, out float heading, out float yawRate);
                // Remake debug: a heavy hull only lurches a little to the side (FlightModel.SideScale).
                float side = Model.SideScale;
                slide *= side; heading *= side; yawRate *= side;
                var mr = Model.StepManeuver(dtMs, yawRate);
                SteerInput = Vector2.zero;
                transform.Rotate(0f, heading * Mathf.Rad2Deg, 0f, Space.Self);
                ManeuverSlide = -transform.right * (slide * metersPerUnit);
                transform.position += (transform.forward * (mr.forwardUnits * metersPerUnit) + ManeuverSlide) * WebFactor;
                SpeedMetersPerSecond = dtMs > 0f ? mr.forwardUnits * metersPerUnit / (dtMs / 1000f) : 0f;
                if (Model.FreeFlight && dtMs > 0f) Model.SyncFree(transform.forward, mr.forwardUnits / dtMs);
                UpdateVisualBank();
                return;
            }

            // The launch / arrival camera: no steering, throttle, boost or levelling (the ship flies on). Nor while a menu,
            // conversation or map holds the controls in multiplayer (Navigation.InputHalted), where the clock runs on: the ship
            // flies on as it was (a player's report: the pause menu still steered it).
            bool halted = Navigation.InputHalted;
            bool live = useBuiltInInput && !inputLocked && !halted;
            bool aimSteers = false;
            if (!live) Model.Braking = false;
            if (inputLocked) freeSettle = true;   // free flight takes over at rest once the fly-in is over (StepFree)
            Vector2 steer = live ? ReadInput() : Vector2.zero;
            if (!inputLocked && !halted && externalSteer.sqrMagnitude > steer.sqrMagnitude) steer = externalSteer;
            if (inputLocked || halted) ViewAimActive = false;
            var mouseSteer = !inputLocked && !halted ? ReadMouseSteer() : Vector2.zero;
            if (!inputLocked && !halted && ViewAimActive && !steeringLocked)
            {
                // View aim: the keys / a stick steer over it and bring the aim along with the nose; else the aim steers
                // (the controller's own output, so the invert options don't apply to it: they apply to the mouse's move).
                if (steer.sqrMagnitude > 1e-4f) ResetViewAim();
                else { steer = mouseSteer; aimSteers = true; }
            }
            else if (mouseSteer.sqrMagnitude > steer.sqrMagnitude) steer = mouseSteer;
            // Remake: a motion controller's gyro (ControllerGyro); Level out re-centres it.
            if (live && !Navigation.PressesBlocked && GameControls.LevelOut.WasPressedThisFrame()) ControllerGyro.Recenter();
            var gyroSteer = live && autopilotTarget == null ? ControllerGyro.Steer(Time.timeScale > 0f ? Time.unscaledDeltaTime : 0f) : Vector2.zero;
            // Added to the other steering (it was the stronger of the two: a tilted controller held the stick off).
            if (gyroSteer != Vector2.zero) steer = new Vector2(Mathf.Clamp(steer.x + gyroSteer.x, -1f, 1f), Mathf.Clamp(steer.y + gyroSteer.y, -1f, 1f));
            SteerInput = steer;
            if (autopilotTarget != null || steeringLocked) steer = Vector2.zero;

            // Model convention: +x = yaw left, +y = pitch down. Map "stick right = turn right".
            var model = aimSteers ? -steer : new Vector2(invertYaw ? steer.x : -steer.x, invertPitch ? steer.y : -steer.y);

            Model.BoostHeld = Model.FreeFlight && BoostInput(live);
            // Chorus flight's drift is held (Drift binding; GameControls' Chorus layout); not while a mode or menu holds the ship.
            Model.DriftHeld = Model.ChorusFlight && live && autopilotTarget == null && !steeringLocked && !Navigation.PressesBlocked
                              && (GameControls.Drift.IsPressed() || touchDrift);
            // Chorus flight's travel boost: toggled by its key (GameControls' Chorus layout), allowed where Navigation says so.
            Model.TravelBoostAllowed = Model.ChorusFlight && Navigation.TravelBoostAllowed && autopilotTarget == null && !steeringLocked;
            if (Model.ChorusFlight && live && !Navigation.PressesBlocked && GameControls.TravelBoost.WasPressedThisFrame()) Model.ToggleTravelBoost();
            if (Model.FreeFlight && autopilotTarget == null && !inputLocked && !steeringLocked)
            {
                // In free look the stick (the right one in this layout) and the mouse turn the camera: the ship flies on.
                if (freeLook == null) freeLook = GetComponent<FreeLookCamera>();
                if (freeLook != null && freeLook.FreeLookActive) model = Vector2.zero;
                StepFree(model, dtMs);
                return;
            }

            var r = Model.Step(model, dtMs, transform.up, transform.right);
            r.forwardUnits *= Navigation.CruiseFactor;   // remake, multiplayer: the held fast-forward is a cruise mode
            if (DriveMs > 0f)   // remake: the Rite of the Star's drive
            {
                r.forwardUnits = DriveMs / metersPerUnit * dtMs / 1000f;
                CapTurn(ref r.pitchDeg, ref r.yawDeg, DriveTurnDegS * dtMs / 1000f);
            }

            if (autopilotTarget != null)
            {
                // PlayerEgo::moveToPosition 0xa8720: turn = min(handling + 2.7, 4), dir += (to - dir) * (int)(dt * turn) / 4096,
                // world up (the ship levels out, no roll).
                float turn = Mathf.Min(stats.handling / 100f + 0.2f * stats.handlingUpgrades + 2.7f, 4f) * Model.TurnScale;   // remake debug: a heavy hull turns slower
                var to = (autopilotTarget() - transform.position).normalized;
                to = AutopilotDirection(transform.forward, transform.right, to);
                // Remake: without the original's (int): at 30 fps it rounds off under 1 %, at 261 fps up to 10 % a frame, a
                // wobble on the autopilot (Discord report, 2026-10-18).
                var dir = (transform.forward + (to - transform.forward) * (dtMs * turn / 4096f)).normalized;
                // The model banks into the turn (#45: it flew the turns flat).
                float turnAngle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(transform.forward, dir), -1f, 1f));
                if (Vector3.Dot(transform.right, dir) > 0f) turnAngle = -turnAngle;
                if (dir.sqrMagnitude > 0f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                Model.AutopilotBank(turnAngle, dtMs, Mathf.Min(Time.unscaledDeltaTime, Time.maximumDeltaTime) * 1000f);
                autopilotBanking = true;
            }
            else if (autopilotBanking) { Model.ResetAutopilotBank(); autopilotBanking = false; }
            if (autopilotTarget == null)
            {
                // Original: yaw positive = left. Unity yaw positive = right, so negate.
                transform.Rotate(r.pitchDeg, -r.yawDeg, r.rollDeg, Space.Self);
                // Remake: manual roll (keys 1 / 3, the touch Level button slid sideways); rolling ends an auto-level.
                float roll = inputLocked || steeringLocked || halted ? 0f : Mathf.Clamp((useBuiltInInput ? GameControls.Roll.ReadValue<float>() : 0f) + touchRoll
                    + Data.VrFlags.FlightRoll, -1f, 1f);
                if (Mathf.Abs(roll) > 0.01f)
                {
                    Model.StopLeveling();
                    transform.Rotate(0f, 0f, -roll * rollDegreesPerSecond * Model.RollScale * dtMs / 1000f, Space.Self);
                }
            }
            transform.position += (transform.forward * (r.forwardUnits * metersPerUnit)
                                + transform.right * (r.sidePushUnits * metersPerUnit)) * WebFactor;
            // The PC version's held strafe (bindings 3350 / 3351 "Strafe left / right"): not while the controls are locked.
            // Remake: on the autopilot too (it slides the ship sideways; the autopilot keeps correcting the heading).
            if (live && !steeringLocked)
            {
                int dir = (GameControls.StrafeRight.IsPressed() ? 1 : 0) - (GameControls.StrafeLeft.IsPressed() ? 1 : 0);
                if (dir != 0) Model.Strafe(dir, dtMs);
            }
            float strafe = Model.StepStrafe(dtMs);
            if (strafe != 0f)
            {
                StrafeSlide = transform.right * (strafe * metersPerUnit);
                transform.position += StrafeSlide;
            }

            SpeedMetersPerSecond = dtMs > 0f ? r.forwardUnits * metersPerUnit / (dtMs / 1000f) : 0f;
            if (Model.FreeFlight && dtMs > 0f) Model.SyncFree(transform.forward, r.forwardUnits / dtMs);   // free flight picks up from here

            UpdateVisualBank();
        }

        /// <summary>Free flight (FlightModel.StepFree): the held thrust / strafe / up-down / roll, the aim, the dampeners.</summary>
        void StepFree(Vector2 aim, float dtMs)
        {
            bool live = useBuiltInInput && !Navigation.InputHalted;
            if (live && !Model.ChorusFlight && GameControls.Dampeners.WasPressedThisFrame()) ToggleDampeners();   // Chorus has none
            var input = new FlightModel.FreeInput
            {
                thrust = live ? Mathf.Clamp(GameControls.Thrust.ReadValue<float>() + touchMove.y, -1f, 1f) : 0f,
                strafe = live ? Mathf.Clamp(GameControls.StrafeAxis.ReadValue<float>() + touchMove.x, -1f, 1f) : 0f,
                hover = live ? Mathf.Clamp(GameControls.Hover.ReadValue<float>() + touchHover, -1f, 1f) : 0f,
                roll = live ? Mathf.Clamp(GameControls.Roll.ReadValue<float>() + touchRoll, -1f, 1f) : 0f,
                aim = aim,
                dampeners = Dampeners,
            };
            // After the launch / arrival fly-in (the original flight at full throttle) the ship comes to rest with its engines
            // off, the dampeners braking it even when they are switched off, until the player thrusts or it has stopped.
            if (freeSettle)
            {
                if (input.thrust != 0f || input.strafe != 0f || input.hover != 0f || Model.BoostHeld || Model.FreeVelocity.sqrMagnitude < 1e-6f) freeSettle = false;
                else input.dampeners = true;
            }
            var r = Model.StepFree(input, dtMs, transform.rotation, transform.up, transform.right);
            if (DriveMs > 0f) CapTurn(ref r.pitchDeg, ref r.yawDeg, DriveTurnDegS * dtMs / 1000f);   // remake: the Star's drive
            transform.Rotate(r.pitchDeg, -r.yawDeg, r.rollDeg, Space.Self);
            var move = (r.move * metersPerUnit + transform.right * (r.sidePushUnits * metersPerUnit)) * WebFactor;
            if (DriveMs > 0f) move = transform.forward * (DriveMs * dtMs / 1000f);
            transform.position += move;
            // The chase camera keeps the sideways part of the move (TargetFollowCamera::translateNoUpdate, as for the
            // strafe): it trails the ship's forward motion and stays square behind it while it slides.
            StrafeSlide = move - transform.forward * Vector3.Dot(move, transform.forward);
            SpeedMetersPerSecond = DriveMs > 0f ? DriveMs : dtMs > 0f ? r.move.magnitude * metersPerUnit / (dtMs / 1000f) : 0f;
            UpdateVisualBank();
        }

        // The dodge bindings (the original: a touch swipe, FlightHud): GameControls' DodgeLeft / DodgeRight (no keyboard default:
        // A / D are the PC version's held strafe; the controller's right stick pushed left / right). A stick binding is left
        // alone in free look, where the right stick turns the camera.
        void ReadDodgeInput()
        {
            if (Navigation.PressesBlocked) return;   // a menu's press (#85)
            if (GameControls.DodgeLeft.WasPressedThisFrame() && !StickInFreeLook(GameControls.DodgeLeft)) RequestDodge(1);
            if (GameControls.DodgeRight.WasPressedThisFrame() && !StickInFreeLook(GameControls.DodgeRight)) RequestDodge(2);
        }

        bool StickInFreeLook(UnityEngine.InputSystem.InputAction a)
        {
            if (freeLook == null) freeLook = GetComponent<FreeLookCamera>();
            if (freeLook == null || !freeLook.FreeLookActive) return false;
            // A quick flick can press and release inside one input update: WasPressedThisFrame holds but activeControl is
            // already gone, so the binding's paths decide (Discord report, 2026-10-17: the right stick dodged in free look).
            var c = a.activeControl;
            if (c != null) return c.path.Contains("Stick", System.StringComparison.OrdinalIgnoreCase);
            foreach (var b in a.bindings)
                if (b.effectivePath != null && b.effectivePath.Contains("Stick", System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        bool brakeOverridden;

        Vector2 ReadInput()
        {
            if (Model.FreeFlight)
            {
                // Free flight: thrust is held (StepFree), the boost too (BoostHeld); the level-out still works.
                Model.Braking = false;
                if (GameControls.LevelOut.WasPressedThisFrame()) Model.AlignToHorizon();
                return Vector2.ClampMagnitude(GameControls.Steer.ReadValue<Vector2>(), 1f);
            }
            // Remake (HOTAS, "Throttle lever (axis)"): a lever moved sets the throttle to its position (-1..1 -> 0..1);
            // left alone, the keys and buttons work as before.
            float lever = GameControls.ThrottleLever.ReadValue<float>();
            if (Mathf.Abs(lever - lastLever) > 0.01f) { lastLever = lever; Model.SetThrottle(Mathf.InverseLerp(-1f, 1f, lever)); }
            float throttle = GameControls.Throttle.ReadValue<float>();
            if (freeLook == null) freeLook = GetComponent<FreeLookCamera>();
            // In free look the throttle keys zoom the camera instead (FreeLookCamera; a controller has no wheel or pinch).
            if (Mathf.Abs(throttle) > 0.01f && (freeLook == null || !freeLook.FreeLookActive))
                Model.ChangeThrottle(throttle * throttleChangePerSecond * (ViewAimStyle ? ViewAimThrottleFactor : 1f) * Time.deltaTime);
            // Brake (S): the engines stop while it is held (FlightModel.Braking); a boost overrides it until it is pressed again.
            bool brake = GameControls.Brake.IsPressed();
            // Presses wait while a menu holds the controls and on the frame it closes (#85: A in the pause, autopilot and quick
            // menus boosted the ship).
            bool presses = !Navigation.PressesBlocked;
            if (!brake) brakeOverridden = false;
            if (presses && brake && GameControls.Boost.WasPressedThisFrame()) brakeOverridden = true;
            Model.Braking = brake && !brakeOverridden;
            // The wheel: +- thrust, 10 % a notch (not while it zooms the free-look camera; MouseWheel: a Samsung tablet's
            // mouse scrolled as it moved).
            if (freeLook == null) freeLook = GetComponent<FreeLookCamera>();
            if (freeLook == null || !freeLook.FreeLookActive)
            {
                float wheel = MouseWheel.Steps(Mouse.current);
                if (Mathf.Abs(wheel) > 0.01f) Model.ChangeThrottle(Mathf.Sign(wheel) * 0.1f);
            }
            if (presses && GameControls.Boost.WasPressedThisFrame()) Model.Boost();
            if (presses && GameControls.LevelOut.WasPressedThisFrame()) Model.AlignToHorizon();
            return Vector2.ClampMagnitude(GameControls.Steer.ReadValue<Vector2>(), 1f);
        }

        /// <summary>The turn rates' units (1/4096 of a turn, PlayerEgo +0x278 / +0x27c) in degrees.</summary>
        public const float RateToDegrees = 360f / 4096f;

        // PlayerEgo::update 0xaa5f4: the model node rolls by -yawRate x 2 pi / 4096 and tilts by pitchRate x 0.25 x 2 pi / 4096,
        // straight from the turn rates, which ramp in (dt H / ((3.3 - sens) 20) a ms) and decay (dt H / 126): no easing of
        // its own. #114: the remake eased toward a fixed angle per stick (+0x25c / +0x258, the frame's input) at 6 / s, so the
        // ship snapped into a bank in ~0.2 s and out of it as fast, where the original's takes ~0.5 s in and ~1.5 s out.
        // Free flight keeps the remake's stick-driven bank; a heavy hull banks less and settles slowly (remake debug, mass).
        void UpdateVisualBank()
        {
            float heavy = Mathf.Lerp(1f, 0.35f, mass);
            if (Model.FreeFlight)
                UpdateVisualBank(Model.VisualYawBank * bankDegreesPerH * heavy, Model.VisualPitchBank * pitchTiltDegreesPerH * heavy);
            else
                UpdateVisualBank(Model.YawRate * RateToDegrees * heavy, Model.PitchRate * 0.25f * RateToDegrees * heavy, mass <= 0f);
        }

        void UpdateVisualBank(float targetBank, float targetTilt, bool direct = false)
        {
            if (visualModel == null) return;
            float k = direct ? 1f : 1f - Mathf.Exp(-bankSmoothing * Mathf.Lerp(1f, 0.2f, mass) * Time.deltaTime);
            bankAngle = Mathf.Lerp(bankAngle, targetBank, k);
            tiltAngle = Mathf.Lerp(tiltAngle, targetTilt, k);
            visualModel.localRotation = Quaternion.Euler(tiltAngle, 0f, bankAngle);
        }

        /// <summary>Push the ship sideways after a collision (decays to 70% per frame like the original).</summary>
        public void OnHitPush(float amount) => Model.AddCollisionPush(amount);

#if UNITY_EDITOR
        void OnValidate()
        {
            if (Application.isPlaying) ApplyStats();
        }
#endif
    }
}
