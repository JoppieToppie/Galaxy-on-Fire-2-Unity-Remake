// SettingsControls.cs
// Settings: the controls options (part of the partial Settings; its fields are in Settings.cs).

using System;
using System.Collections.Generic;
using UnityEngine;
using R = GoF2Remake.Data.SessionRules;

namespace GoF2Remake.Data
{
    public static partial class Settings
    {
        /// <summary>Steering sensitivity (FlightModel.Sensitivity, 0..2.2).</summary>
        public static float Sensitivity { get => Get("sensitivity", 1f); set => Set("sensitivity", Mathf.Clamp(value, 0f, 2.2f)); }
        /// <summary>Flight steering, up / down inverted (options[0x10]'s "Invert controls", 500; every input: stick, keys,
        /// touch, tilt, mouse).</summary>
        public static bool InvertPitch { get => GetBool("invertPitch", false); set { cache.Remove("invertTurretY"); SetBool("invertPitch", value); } }
        /// <summary>Remake: flight steering, left / right inverted.</summary>
        public static bool InvertYaw { get => GetBool("invertYaw", false); set { cache.Remove("invertTurretX"); SetBool("invertYaw", value); } }
        /// <summary>Remake (a players' request): the manual turret view inverted on its own, up / down and left / right
        /// (PlayerTurret). Until set, each follows the flight's (#103's behaviour; the flight setters drop the cached value).</summary>
        public static bool InvertTurretY { get => GetBool("invertTurretY", InvertPitch); set => SetBool("invertTurretY", value); }
        public static bool InvertTurretX { get => GetBool("invertTurretX", InvertYaw); set => SetBool("invertTurretX", value); }
        /// <summary>Remake: the mining minigame's drill inverted on its own, up / down and left / right.</summary>
        public static bool InvertDrillY { get => GetBool("invertDrillY", false); set => SetBool("invertDrillY", value); }
        public static bool InvertDrillX { get => GetBool("invertDrillX", false); set => SetBool("invertDrillX", value); }
        /// <summary>Remake (#121): the cameras that turn round the ship or look around by a drag, a stick or keys inverted on
        /// their own, up / down and left / right: free look, Action Freeze, Inspect ship, the photo tools' free camera and the
        /// Mod Builder's views (not the flight's steering, which has its own pair).</summary>
        public static bool InvertOrbitY { get => GetBool("invertOrbitY", false); set => SetBool("invertOrbitY", value); }
        public static bool InvertOrbitX { get => GetBool("invertOrbitX", false); set => SetBool("invertOrbitX", value); }
        /// <summary>Remake: the camera button's cycle includes the cockpit view (FreeLookCamera.NextMode); off, only a held
        /// camera button or the "Cockpit view" binding reaches it.</summary>
        public static bool CockpitInCameraCycle { get => GetBool("cockpitInCycle", false); set => SetBool("cockpitInCycle", value); }
        /// <summary>An orbit / look camera's turn input with InvertOrbitX / InvertOrbitY applied.</summary>
        public static Vector2 OrbitTurn(Vector2 d) => new Vector2(InvertOrbitX ? -d.x : d.x, InvertOrbitY ? -d.y : d.y);
        /// <summary>Globals::mouseCursorActivated (the PC version): the mouse moves the crosshair and steers (desktop only).</summary>
        public static bool MouseSteering { get => GetBool("mouseSteering", true); set => SetBool("mouseSteering", value); }
        /// <summary>Mouse aim: the pointer moves a world-space aim direction and the ship follows it. Off keeps the
        /// virtual joystick used by MouseSteering. View aim remains a legacy alias for this behavior.</summary>
        public static bool MouseAim { get => GetBool("mouseAim", false); set => SetBool("mouseAim", value); }
        /// <summary>The "Mouse control" option over the two above: 0 off (the cursor clicks the HUD), 1 steer (the ship turns
        /// while the crosshair is off the centre), 2 aim (it turns to the reticle and stops). Off keeps MouseAim, so M brings
        /// back the mode used last.</summary>
        public static int MouseControl
        {
            get => !MouseSteering ? 0 : MouseAim ? 2 : 1;
            set { if (value > 0) MouseAim = value == 2; MouseSteering = value > 0; }
        }
        /// <summary>Mouse aim, and mouse steering in Free flight: how far the main guns turn off the nose, sideways and up / down each. EVERSPACE 2's
        /// UWeaponComponent (bShootWeaponsAtFocusLocation, MinMaxYawAngle / MinMaxPitchAngle +-22.5 by default): its guns
        /// fire at the point under the crosshair and stop at the edge of that range.</summary>
        public const float MouseGunReachDegrees = 22.5f;
        /// <summary>VR eye aim and eye targeting: the guns converge on the gaze only within this angle of the nose.</summary>
        public const float EyeAimConeDegrees = 4f;
        public static int ReticleSizePercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("reticleSize", 100f)), 100, 200); set => Set("reticleSize", Mathf.Clamp(value, 100, 200)); }
        public static bool ReticleHighContrast { get => GetBool("reticleHighContrast", false); set => SetBool("reticleHighContrast", value); }
        public static int ReticleColor { get => Mathf.Clamp(Mathf.RoundToInt(Get("reticleColor", 0f)), 0, 5); set => Set("reticleColor", Mathf.Clamp(value, 0, 5)); }
        /// <summary>Remake: the controller hints' button icons (InputMode.Style): 0 Auto (the controller last used: Sony's
        /// PlayStation, Nintendo's Switch, any other Xbox), 1 always Xbox, 2 always PlayStation, 3 always Switch (#162).</summary>
        public static int PadGlyphs { get => Mathf.Clamp(Mathf.RoundToInt(Get("padGlyphs", PadGlyphsAuto)), 0, 3); set => Set("padGlyphs", Mathf.Clamp(value, 0, 3)); }
        /// <summary>Remake (#162, a player's request): on a Nintendo controller A (right) confirms and B (bottom) goes back,
        /// as on a Switch: InputMode swaps its buttonSouth / buttonEast in every event, so every binding and direct read
        /// follows. Off: by position, like an Xbox or PlayStation pad (the Input System's own mapping). On by default.</summary>
        public static bool NintendoLayout { get => GetBool("nintendoLayout", true); set => SetBool("nintendoLayout", value); }
        /// <summary>Remake: mouse steering's dead zone, a fraction of the steering range around the centre (0 = none, the
        /// original's: PlayerEgo::update steers by the raw offset).</summary>
        public static float MouseDeadzone { get => Get("mouseDeadzone", DefaultMouseDeadzone); set => Set("mouseDeadzone", Mathf.Clamp(value, 0f, 0.3f)); }
        /// <summary>Remake: the mouse's speed in flight (MouseMove: steering, the mining drill, free look), 1 = a pixel per
        /// count. The original's PC cursor moved at the system's pointer speed and its sensitivity option didn't apply to the
        /// mouse (PlayerEgo::up's fixed divisor 12); the Input System reads the raw counts, so a high-DPI mouse steered at
        /// full deflection after a flick (Discord "Mouse Sensitivity seems to do nothing").</summary>
        public static float MouseSensitivity { get => Get("mouseSensitivity", 1f); set => Set("mouseSensitivity", Mathf.Clamp(value, MouseSensitivityMin, MouseSensitivityMax)); }
        /// <summary>A mouse movement (Mouse.delta) at the MouseSensitivity option.</summary>
        public static Vector2 MouseMove(Vector2 delta) => delta * MouseSensitivity;
        /// <summary>Remake: how the player's ship flies (FlightStyles): the original's (a throttle, the ship always flying
        /// forward) or free flight after EVERSPACE 2 (thrust, strafe and up / down held, inertial dampeners, the mouse aiming
        /// through a virtual joystick; Flight.FlightModel's free mode). It also switches the key layout (GameControls).
        /// Remake (2026-11-11): or Chorus's (FlightStyles.Chorus, FlightModel.StepChorus: forward-only thrust, a held boost and
        /// a held drift), with its own key layout.</summary>
        public static int FlightStyle { get => Mathf.Clamp(Mathf.RoundToInt(Get("flightStyle", FlightStyles.Original)), 0, FlightStyles.Count - 1); set => Set("flightStyle", Mathf.Clamp(value, 0, FlightStyles.Count - 1)); }
        /// <summary>Converts the old View aim choice to the new Original + Mouse aim pair. Kept explicit so loading a
        /// save can migrate once without changing the legacy option's meaning for callers that still display it.</summary>
        public static void MigrateViewAimSetting()
        {
            if (FlightStyle == FlightStyles.ViewAim && !MouseAim)
            {
                MouseAim = true;
                FlightStyle = FlightStyles.Original;
            }
        }
        /// <summary>Remake: EVERSPACE 2's auto-roll in free flight (FlightModel.AutoRoll): the ship rolls itself level with the
        /// horizon, gently, once it leans past 15 degrees; off by default (EVERSPACE 2 turns it on for a controller only).</summary>
        public static bool AutoRoll { get => GetBool("autoRoll", false); set => SetBool("autoRoll", value); }
        /// <summary>Remake: Discord Rich Presence (DiscordPresence, desktop).</summary>
        public static bool DiscordPresence { get => GetBool("discordPresence", true); set => SetBool("discordPresence", value); }
        /// <summary>options[0x11] = 0: the accelerometer steers (MGame::handleAccelerometer).</summary>
        public static bool TiltSteering { get => GetBool("tiltSteering", false); set => SetBool("tiltSteering", value); }
        /// <summary>options+0x18: the tilt sensitivity, 0..1 (default 1, the maximum).</summary>
        public static float TiltSensitivity { get => Get("tiltSensitivity", 1f); set => Set("tiltSensitivity", Mathf.Clamp01(value)); }
        /// <summary>Remake (Windows): a motion controller's gyro steers (ControllerGyro, JoyShockLibrary).</summary>
        public static bool GyroSteering { get => GetBool("gyroSteering", false); set => SetBool("gyroSteering", value); }
        /// <summary>Remake: the gyro's speed; 1 = a full steering offset for 20 degrees of controller rotation.</summary>
        public static float GyroSensitivity { get => Get("gyroSensitivity", 1f); set => Set("gyroSensitivity", Mathf.Clamp(value, 0.25f, 3f)); }
        /// <summary>options+0x1c / +0x20: the calibrated position (Globals::init 0.6 / 0.6).</summary>
        public static float TiltCalX { get => Get("tiltCalX", 0.6f); set => Set("tiltCalX", value); }
        public static float TiltCalZ { get => Get("tiltCalZ", 0.6f); set => Set("tiltCalZ", value); }
        public static bool TiltCalibrated { get => GetBool("tiltCalibrated", false); set => SetBool("tiltCalibrated", value); }
        /// <summary>Remake: haptic feedback strength, 0..1 (0 = off): the controller's rumble and the phone's vibration
        /// (Haptics). Full by default.</summary>
        public static float HapticsIntensity { get => Get("haptics", 1f); set => Set("haptics", Mathf.Clamp01(value)); }
        /// <summary>Controller stick dead zone (InputSettings.defaultDeadzoneMin).</summary>
        /// <summary>Remake (#61, the original's Options > Controls > Configure, options+0x54 / +0x58): where the touch
        /// controls' left group (the stick) and right cluster (fire) sit, 0 = highest, 1 = lowest the original allows;
        /// -1 = the original's defaults (S 415, F 365; TouchControls).</summary>
        public static float TouchLeftHeight { get => Get("touchLeftHeight", -1f); set => Set("touchLeftHeight", value < 0f ? -1f : Mathf.Clamp01(value)); }
        public static float TouchRightHeight { get => Get("touchRightHeight", -1f); set => Set("touchRightHeight", value < 0f ? -1f : Mathf.Clamp01(value)); }
        /// <summary>Remake (the user's request, 2026-10-27): a touch on the stick's area moves the stick under the thumb (that
        /// spot is the centre, no deflection) and it goes back to its place when let go; off = the original's fixed stick.</summary>
        public static bool FloatingTouchStick { get => GetBool("floatingTouchStick", false); set => SetBool("floatingTouchStick", value); }
        /// <summary>Remake (a player's wish, 2026-10-17): how solid the touch controls are drawn, 0.3..1 (TouchControls.Draw).</summary>
        public static float TouchOpacity { get => Mathf.Clamp(Get("touchOpacity", 1f), 0.3f, 1f); set => Set("touchOpacity", Mathf.Clamp(value, 0.3f, 1f)); }
        public static float StickDeadzone { get => Get("stickDeadzone", DefaultDeadzone); set => Set("stickDeadzone", Mathf.Clamp(value, 0.05f, 0.4f)); }
        /// <summary>VR's virtual flight stick dead zone, applied before its response curve.</summary>
        public static float VrStickDeadzone { get => Get("vrStickDeadzone", 0.12f); set => Set("vrStickDeadzone", Mathf.Clamp(value, 0f, 0.35f)); }
        /// <summary>VR's virtual flight stick exponent: 1 is linear, larger values soften the centre.</summary>
        public static float VrStickExponent { get => Get("vrStickExponent", 1.35f); set => Set("vrStickExponent", Mathf.Clamp(value, 0.5f, 2.5f)); }
        /// <summary>VR: put roll on the right-stick horizontal axis while the left stick keeps yaw and pitch.</summary>
        public static bool VrStickSeparateYawRoll { get => GetBool("vrStickSeparateYawRoll", false); set => SetBool("vrStickSeparateYawRoll", value); }
        /// <summary>VR: show a level line fixed to the cockpit instead of leaving the horizon entirely to the view.</summary>
        public static bool VrCockpitHorizon { get => GetBool("vrCockpitHorizon", false); set => SetBool("vrCockpitHorizon", value); }
        public const int VrPointController = 0, VrPointEyes = 1, VrPointEyesDwell = 2;
        public const int VrFoveationOff = 0, VrFoveationLow = 1, VrFoveationMedium = 2, VrFoveationHigh = 3;
        public static int VrPointWith { get => Mathf.Clamp(Mathf.RoundToInt(Get("vrPointWith", VrPointController)), VrPointController, VrPointEyesDwell); set => Set("vrPointWith", Mathf.Clamp(value, VrPointController, VrPointEyesDwell)); }
        public static float VrDwellTime { get => Mathf.Clamp(Get("vrDwellTime", 1.2f), 0.6f, 2f); set => Set("vrDwellTime", Mathf.Clamp(value, 0.6f, 2f)); }
        public static bool VrTargetWithEyes { get => GetBool("vrTargetWithEyes", false); set => SetBool("vrTargetWithEyes", value); }
        public static bool VrAimWithEyes { get => GetBool("vrAimWithEyes", false); set => SetBool("vrAimWithEyes", value); }
        public static int VrFoveation { get => Mathf.Clamp(Mathf.RoundToInt(Get("vrFoveation", VrFoveationOff)), VrFoveationOff, VrFoveationHigh); set => Set("vrFoveation", Mathf.Clamp(value, VrFoveationOff, VrFoveationHigh)); }
    }
}
