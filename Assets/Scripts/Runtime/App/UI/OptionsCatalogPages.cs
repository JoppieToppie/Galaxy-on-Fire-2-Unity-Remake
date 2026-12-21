// OptionsCatalogPages.cs
// OptionsCatalog: the Graphics, Controls and Gameplay pages' rows, which All() adds after the Sound page's
// (part of the partial OptionsCatalog; its tables and helpers are in OptionsCatalog.cs).

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.UI
{
    public static partial class OptionsCatalog
    {

        // ---- controls and gameplay ----
        /// <summary>All()'s Options > Controls and the key bindings rows.</summary>
        static void AddControls(List<OptionDef> list)
        {
            // MenuTouchWindow state 8: 490 Touch / 491 Accelerometer pictures (options[0x11]), 492 Steering Calibration
            // (493, then OK stores the device's position), the sensitivity slider per mode (+0x14 / +0x18).
            if (Flight.TiltSteering.Available)
            {
                list.Add(Choice("steering", OptionPage.Controls, () => X("steering", "Steering"), true,
                    () => new[] { Localization.Get(490), Localization.Get(491) },
                    () => Settings.TiltSteering ? 1 : 0, i =>
                    {
                        bool tilt = i == 1;
                        if (tilt && !Settings.TiltCalibrated) Flight.TiltSteering.Calibrate();   // remake: calibrate on first use
                        Settings.TiltSteering = tilt;
                    }));
                list.Add(new OptionDef
                {
                    id = "calibrate", page = OptionPage.Controls, kind = OptionKind.Button, label = () => Localization.Get(492),
                    description = () => Localization.Get(493), action = Flight.TiltSteering.Calibrate,
                });
                list.Add(Slider("tiltSensitivity", OptionPage.Controls, () => Localization.Get(499) + " (" + Localization.Get(491) + ")", 0f, 1f,
                    () => Settings.TiltSensitivity, v => Settings.TiltSensitivity = v, v => Mathf.RoundToInt(v * 100f).ToString()));
            }
            list.Add(Slider("sensitivity", OptionPage.Controls, () => Localization.Get(499), 0.2f, 2.2f,
                () => Settings.Sensitivity, v => Settings.Sensitivity = v, v => v.ToString("0.0")));
            // Remake: the touch fire button's double-press autofire for the keys, the mouse and the controller.
            list.Add(Toggle("keyAutofire", OptionPage.Controls, () => X("keyAutofire", "Double-press fire for auto-fire"),
                () => Settings.KeyAutofire, v => Settings.KeyAutofire = v));
            // Remake (#37): Level out levels the nose too (the original: the roll only).
            list.Add(Toggle("levelPitch", OptionPage.Controls, () => X("levelPitch", "Level out also levels the nose"),
                () => Settings.LevelPitch, v => Settings.LevelPitch = v));
            // Remake: EVERSPACE 2's auto-roll in free flight (FlightModel.AutoRoll; off by default, as ES2 has it for keyboard and mouse).
            list.Add(Toggle("autoRoll", OptionPage.Controls, () => X("autoRoll", "Auto-roll to the horizon (free flight)"),
                () => Settings.AutoRoll, v => Settings.AutoRoll = v));
            // Remake: EVERSPACE 2's boost as a toggle (its GetBoostAsToggle setting; ShipController.BoostInput).
            list.Add(Toggle("boostToggle", OptionPage.Controls, () => X("boostToggle", "Boost is a toggle (free flight)"),
                () => Settings.BoostToggle, v => Settings.BoostToggle = v));
            // options[0x10] "Invert controls" (500), split per axis; the mining drill has its own pair.
            list.Add(Toggle("invert", OptionPage.Controls, () => X("invertY", "Invert up / down"), () => Settings.InvertPitch, v => Settings.InvertPitch = v));
            list.Add(Toggle("invertYaw", OptionPage.Controls, () => X("invertX", "Invert left / right"), () => Settings.InvertYaw, v => Settings.InvertYaw = v));
            list.Add(Toggle("invertDrillY", OptionPage.Controls, () => X("invertDrillY", "Mining drill: invert up / down"), () => Settings.InvertDrillY, v => Settings.InvertDrillY = v));
            list.Add(Toggle("invertDrillX", OptionPage.Controls, () => X("invertDrillX", "Mining drill: invert left / right"), () => Settings.InvertDrillX, v => Settings.InvertDrillX = v));
            list.Add(Toggle("invertTurretY", OptionPage.Controls, () => X("invertTurretY", "Turret view: invert up / down"), () => Settings.InvertTurretY, v => Settings.InvertTurretY = v));
            list.Add(Toggle("invertTurretX", OptionPage.Controls, () => X("invertTurretX", "Turret view: invert left / right"), () => Settings.InvertTurretX, v => Settings.InvertTurretX = v));
            // Remake (#121): the cameras turned round the ship (free look, Action Freeze, Inspect ship) have their own pair.
            var orbitY = Toggle("invertOrbitY", OptionPage.Controls, () => X("invertOrbitY", "Camera views: invert up / down"),
                () => Settings.InvertOrbitY, v => Settings.InvertOrbitY = v);
            orbitY.description = () => X("invertOrbitHelp", "For cameras you turn around the ship: free look, Action Freeze, Inspect ship, the Mod Builder.");
            list.Add(orbitY);
            var orbitX = Toggle("invertOrbitX", OptionPage.Controls, () => X("invertOrbitX", "Camera views: invert left / right"),
                () => Settings.InvertOrbitX, v => Settings.InvertOrbitX = v);
            orbitX.description = orbitY.description;
            list.Add(orbitX);
            // Remake: the cockpit view as a step of the camera button's cycle again (FreeLookCamera.NextMode; not in VR).
            var cockpitCycle = Toggle("cockpitInCycle", OptionPage.Controls, () => X("cockpitInCycle", "Camera button: include the cockpit view"),
                () => Settings.CockpitInCameraCycle, v => Settings.CockpitInCameraCycle = v);
            cockpitCycle.description = () => X("cockpitInCycleHelp", "On: the camera button also steps through the cockpit view. Off: hold the camera button or use the cockpit view key.");
            list.Add(cockpitCycle);
            if (Flight.ControllerGyro.Supported)
            {
                list.Add(Toggle("gyroSteering", OptionPage.Controls, () => X("gyroSteering", "Controller gyro (DualSense, DualShock 4, Switch Pro)"),
                    () => Settings.GyroSteering, v => { Settings.GyroSteering = v; Flight.ControllerGyro.Recenter(); }));
                list.Add(Slider("gyroSensitivity", OptionPage.Controls, () => X("gyroSensitivity", "Gyro sensitivity"), 0.25f, 3f,
                    () => Settings.GyroSensitivity, v => Settings.GyroSensitivity = v, v => v.ToString("0.00")));
            }
            {
                // Phones and tablets show them while a mouse is connected (Android: mouse steering by pointer capture).
                Func<bool> hasMouse = () => !Application.isMobilePlatform || UnityEngine.InputSystem.Mouse.current != null;
                var mouseSteering = Toggle("mouseSteering", OptionPage.Controls, () => X("mouseSteering", "Mouse steering"), () => Settings.MouseSteering, v => Settings.MouseSteering = v);
                mouseSteering.visible = hasMouse;
                list.Add(mouseSteering);
                var mouseAim = Toggle("mouseAim", OptionPage.Controls, () => X("mouseAim", "Mouse aim"), () => Settings.MouseAim, v => Settings.MouseAim = v);
                mouseAim.description = () => X("mouseAimHelp", "The reticle follows the mouse and the ship turns toward it. Off: the mouse is a virtual joystick.");
                mouseAim.visible = hasMouse;
                list.Add(mouseAim);
                // Remake: a dead zone around the centre, so a mouse near the middle leaves the ship flying straight.
                var mouseDeadzone = Slider("mouseDeadzone", OptionPage.Controls, () => X("mouseDeadzone", "Mouse steering dead zone"), 0f, 0.3f,
                    () => Settings.MouseDeadzone, v => Settings.MouseDeadzone = v, Percent);
                mouseDeadzone.description = () => X("mouseDeadzoneHelp", "How far the mouse can move from the centre before the ship turns.");
                mouseDeadzone.visible = hasMouse;
                list.Add(mouseDeadzone);
                // Remake (Discord "Mouse Sensitivity seems to do nothing"): Sensitivity doesn't apply to the mouse (the PC
                // version's), and the raw counts of a high-DPI mouse were too fast.
                var mouseSensitivity = Slider("mouseSensitivity", OptionPage.Controls, () => X("mouseSensitivity", "Mouse sensitivity"),
                    Settings.MouseSensitivityMin, Settings.MouseSensitivityMax, () => Settings.MouseSensitivity, v => Settings.MouseSensitivity = v,
                    v => v.ToString("0.00"));
                mouseSensitivity.description = () => X("mouseSensitivityHelp", "How far the mouse moves the crosshair: steering, the mining drill and free look.");
                mouseSensitivity.visible = hasMouse;
                list.Add(mouseSensitivity);
                var reticleSize = Choice("reticleSize", OptionPage.Controls, () => X("reticleSize", "Reticle size"), true,
                    () => new[] { "100 %", "150 %", "200 %" }, () => Settings.ReticleSizePercent == 100 ? 0 : Settings.ReticleSizePercent == 150 ? 1 : 2,
                    i => Settings.ReticleSizePercent = new[] { 100, 150, 200 }[Mathf.Clamp(i, 0, 2)]);
                reticleSize.description = () => X("reticleSizeHelp", "Sizes the flight and VR reticles.");
                list.Add(reticleSize);
                var reticleContrast = Toggle("reticleHighContrast", OptionPage.Controls, () => X("reticleHighContrast", "High-contrast reticle"),
                    () => Settings.ReticleHighContrast, v => Settings.ReticleHighContrast = v);
                reticleContrast.description = () => X("reticleHighContrastHelp", "Uses a thick outline and bright fill for clearer aiming.");
                list.Add(reticleContrast);
                var reticleColor = Choice("reticleColor", OptionPage.Controls, () => X("reticleColor", "Reticle colour"), false,
                    () => new[] { X("reticleColorBlue", "Blue"), X("reticleColorWhite", "White"), X("reticleColorYellow", "Yellow"), X("reticleColorCyan", "Cyan"), X("reticleColorGreen", "Green"), X("reticleColorRed", "Red") },
                    () => Settings.ReticleColor, i => Settings.ReticleColor = i);
                reticleColor.description = () => X("reticleColorHelp", "Chooses the colour of the flight and VR reticles.");
                list.Add(reticleColor);
            }
            // Remake (#61): the original's Configure screen (Options > Controls, 494 / 495) moved the touch controls' left
            // group and right cluster up and down; here as two sliders, shown when the touch controls are in use.
            foreach (bool right in new[] { false, true })
            {
                bool r = right;
                var touchHeight = Slider(r ? "touchRightHeight" : "touchLeftHeight", OptionPage.Controls,
                    () => r ? X("touchRightHeight", "Touch controls height: fire buttons") : X("touchLeftHeight", "Touch controls height: stick"), 0f, 1f,
                    () => { float v = r ? Settings.TouchRightHeight : Settings.TouchLeftHeight; return v < 0f ? TouchControls.DefaultHeight01(r) : v; },
                    v => { if (r) Settings.TouchRightHeight = v; else Settings.TouchLeftHeight = v; }, Percent);
                touchHeight.description = () => X("touchHeightHelp", "0 % is the highest place, 100 % the lowest.");
                touchHeight.visible = () => Application.isMobilePlatform || InputMode.Current == InputKind.Touch;
                list.Add(touchHeight);
            }
            // Remake: the touch stick moves under the thumb that touches its area and back when let go.
            var floatingStick = Toggle("floatingTouchStick", OptionPage.Controls, () => X("floatingTouchStick", "Touch stick follows your thumb"),
                () => Settings.FloatingTouchStick, v => Settings.FloatingTouchStick = v);
            floatingStick.description = () => X("floatingTouchStickHelp", "Touching near the stick moves it under your thumb, so the ship doesn't turn until you move it. It goes back to its place when you let go.");
            floatingStick.visible = () => Application.isMobilePlatform || InputMode.Current == InputKind.Touch;
            list.Add(floatingStick);
            // Remake: how solid the touch controls are drawn (TouchControls.Draw), 30..100 %.
            var touchOpacity = Slider("touchOpacity", OptionPage.Controls, () => X("touchOpacity", "Touch controls opacity"), 0.3f, 1f,
                () => Settings.TouchOpacity, v => Settings.TouchOpacity = v, Percent);
            touchOpacity.description = () => X("touchOpacityHelp", "How solid the stick and buttons on screen are; menus stay opaque.");
            touchOpacity.visible = floatingStick.visible;
            list.Add(touchOpacity);
            // Remake VR: the cockpit's grabbable stick (right grip) and throttle lever (left grip), else the controllers as a gamepad.
            var vrGrab = Toggle("vrGrabControls", OptionPage.Controls, () => X("vrGrabControls", "VR flight: grab the stick and throttle"),
                () => Settings.VrGrabControls, v => Settings.VrGrabControls = v);
            vrGrab.visible = () => Vr.VrMode.Enabled;
            list.Add(vrGrab);
            var vrDeadzone = Slider("vrStickDeadzone", OptionPage.Controls, () => X("vrStickDeadzone", "VR stick dead zone"), 0f, 0.35f,
                () => Settings.VrStickDeadzone, v => Settings.VrStickDeadzone = v, Percent);
            vrDeadzone.description = () => X("vrStickDeadzoneHelp", "A small centre zone stops an unsteady thumbstick from turning the ship.");
            vrDeadzone.visible = () => Vr.VrMode.Enabled;
            list.Add(vrDeadzone);
            var vrCurve = Slider("vrStickExponent", OptionPage.Controls, () => X("vrStickExponent", "VR stick response curve"), 0.5f, 2.5f,
                () => Settings.VrStickExponent, v => Settings.VrStickExponent = v, v => v.ToString("0.00"));
            vrCurve.description = () => X("vrStickExponentHelp", "Higher values soften small movements while keeping full deflection at the edge.");
            vrCurve.visible = () => Vr.VrMode.Enabled;
            list.Add(vrCurve);
            var vrRoll = Toggle("vrStickSeparateYawRoll", OptionPage.Controls, () => X("vrStickSeparateYawRoll", "VR stick: separate yaw and roll"),
                () => Settings.VrStickSeparateYawRoll, v => Settings.VrStickSeparateYawRoll = v);
            vrRoll.description = () => X("vrStickSeparateYawRollHelp", "Left stick steers yaw and pitch; right stick left and right rolls the ship.");
            vrRoll.visible = () => Vr.VrMode.Enabled;
            list.Add(vrRoll);
            var vrHorizon = Toggle("vrCockpitHorizon", OptionPage.Controls, () => X("vrCockpitHorizon", "VR cockpit-fixed horizon line"),
                () => Settings.VrCockpitHorizon, v => Settings.VrCockpitHorizon = v);
            vrHorizon.description = () => X("vrCockpitHorizonHelp", "Shows a level line fixed to the cockpit for a steadier reference while turning.");
            vrHorizon.visible = () => Vr.VrMode.Enabled;
            list.Add(vrHorizon);
            var vrReticle = Toggle("vrAimReticle", OptionPage.Controls, () => X("vrAimReticle", "VR ship-fixed aim reticle"),
                () => Settings.VrAimReticle, v => Settings.VrAimReticle = v);
            vrReticle.description = () => X("vrAimReticleHelp", "Keeps a reticle on the ship's forward axis and shows lock, scanner and travel status beside it.");
            vrReticle.visible = () => Vr.VrMode.Enabled;
            list.Add(vrReticle);
            Func<bool> gazeAvailable = () => Vr.VrMode.Headset && Vr.VrEyeGaze.Current != null && Vr.VrEyeGaze.Current.IsTracked;
            list.Add(new OptionDef { id = "vrEyeTrackingStatus", page = OptionPage.Controls, kind = OptionKind.Button,
                label = () => gazeAvailable() ? X("vrEyeTrackingAvailable", "Eye tracking: available") : X("vrEyeTrackingUnavailable", "Eye tracking: not available"),
                description = () => X("vrEyeTrackingStatusHelp", "Available when the headset's runtime offers eye gaze (XR_EXT_eye_gaze_interaction) and is tracking your eyes. The eye options below need it. Eye data stays on this machine."),
                action = () => { }, visible = () => Vr.VrMode.Enabled, enabled = () => false });
            var pointWith = Choice("vrPointWith", OptionPage.Controls, () => X("vrPointWith", "Point with"), true,
                () => new[] { X("vrPointController", "Controller"), X("vrPointEyes", "Eyes"), X("vrPointEyesDwell", "Eyes + dwell") },
                () => Settings.VrPointWith, i => Settings.VrPointWith = i);
            pointWith.description = () => X("vrPointWithHelp", "Eyes move the panel pointer; the controller trigger or A button clicks. Eye data stays on this machine.");
            pointWith.visible = () => Vr.VrMode.Enabled; pointWith.enabled = gazeAvailable; list.Add(pointWith);
            var dwell = Slider("vrDwellTime", OptionPage.Controls, () => X("vrDwellTime", "Dwell time"), 0.6f, 2f,
                () => Settings.VrDwellTime, v => Settings.VrDwellTime = v, v => v.ToString("0.0") + " s");
            dwell.description = () => X("vrDwellTimeHelp", "How long to look at a control before Eyes + dwell clicks it. Eye data stays on this machine.");
            dwell.visible = () => Vr.VrMode.Enabled && Settings.VrPointWith == Settings.VrPointEyesDwell; dwell.enabled = gazeAvailable; list.Add(dwell);
            var targetEyes = Toggle("vrTargetWithEyes", OptionPage.Controls, () => X("vrTargetWithEyes", "Target with eyes"),
                () => Settings.VrTargetWithEyes, v => Settings.VrTargetWithEyes = v);
            targetEyes.description = () => X("vrTargetWithEyesHelp", "Select target picks the ship nearest your gaze within 4°. With no gaze or no ship there, the usual choice is used. Eye data stays on this machine.");
            targetEyes.visible = () => Vr.VrMode.Enabled; targetEyes.enabled = gazeAvailable; list.Add(targetEyes);
            var aimEyes = Toggle("vrAimWithEyes", OptionPage.Controls, () => X("vrAimWithEyes", "Aim with eyes"),
                () => Settings.VrAimWithEyes, v => Settings.VrAimWithEyes = v);
            aimEyes.description = () => X("vrAimWithEyesHelp", "Converges the guns on your gaze point within the same 4° cone as mouse aim. Missiles are unchanged. Eye data stays on this machine.");
            aimEyes.visible = () => Vr.VrMode.Enabled; aimEyes.enabled = gazeAvailable; list.Add(aimEyes);
            var foveation = Choice("vrFoveation", OptionPage.Controls, () => X("vrFoveation", "VR foveated rendering"), true,
                () => new[] { X("off", "Off"), X("low", "Low"), X("medium", "Medium"), X("high", "High") },
                () => Settings.VrFoveation, i => Settings.VrFoveation = i);
            foveation.description = () => X("vrFoveationHelp", "Reduces the game's own VR rendering cost where the runtime supports it. SteamVR's Frame streaming foveation is separate. Eye data stays on this machine.");
            foveation.visible = () => Vr.VrMode.Enabled; foveation.enabled = () => Vr.VrFoveation.Available; list.Add(foveation);
            // Remake: haptic feedback (Haptics), the controller's rumble and the phone's vibration; moving it plays a sample.
            var haptics = Slider("haptics", OptionPage.Controls, () => X("haptics", "Vibration"), 0f, 1f,
                () => Settings.HapticsIntensity, v => { Settings.HapticsIntensity = v; Flight.Haptics.Preview(); },
                v => v <= 0f ? X("off", "Off") : Percent(v));
            haptics.fromShown = v => v / 100f;
            haptics.description = () => Application.isMobilePlatform
                ? X("hapticsHelpMobile", "Phone vibration and controller rumble for hits, explosions, boosts, jumps and mining.")
                : X("hapticsHelp", "Controller rumble for hits, explosions, shots, boosts, jumps and mining.");
            list.Add(haptics);
            list.Add(Slider("deadzone", OptionPage.Controls, () => X("deadzone", "Stick dead zone"), 0.05f, 0.4f,
                () => Settings.StickDeadzone, v => Settings.StickDeadzone = v, Percent));
            // Remake: the controller hints' button icons (InputMode.Style, PadGlyph): the controller in use, or always one style.
            list.Add(Choice("padGlyphs", OptionPage.Controls, () => X("padGlyphs", "Controller button icons"), true,
                () => new[] { X("padGlyphsAuto", "Auto"), "Xbox", "PlayStation", "Switch" },
                () => Settings.PadGlyphs, i => Settings.PadGlyphs = i,
                () => X("padGlyphsHelp", "Auto: PlayStation buttons for a DualSense or DualShock, Switch buttons for a Nintendo controller, Xbox buttons for others.")));
            // Remake (#162, a player's request): a Nintendo controller confirms with A (right) and goes back with B (bottom), as
            // on a Switch (InputMode.SwapFaceButtons); off, by position like other pads.
            list.Add(Described(Toggle("nintendoLayout", OptionPage.Controls, () => X("nintendoLayout", "Nintendo button layout"),
                () => Settings.NintendoLayout, v => Settings.NintendoLayout = v),
                () => X("nintendoLayoutHelp", "On a Nintendo controller, A (right) confirms and B (bottom) goes back, as on a Switch. Off: by position, as on Xbox and PlayStation controllers.")));
            // Remake: every flight control rebindable (GameControls): two keyboard / mouse keys and a controller button each.
            list.Add(new OptionDef
            {
                id = "resetBindings", page = OptionPage.Bindings, kind = OptionKind.Button,
                label = () => X("resetBindings", "Reset key bindings"),
                // Which layout the list shows: each flight style has its own (GameControls.ApplyStyle).
                description = () =>
                {
                    Flight.GameControls.ApplyStyle();   // the layout of the style in use (a mod's or an event's too)
                    return string.Format(X("bindingsLayout", "Key layout: {0}. The Flight style option under {1} switches it."),
                                         StyleName(FlightStyles.Current),
                                         PageTitle(OptionPage.Controls))
                           + (FlightStyles.Forced ? " " + FlightStyleForcedNote() : "")
                           + " " + X("bindingsHelp", "Pick a key or button to change it. Esc cancels. Delete, × or a right click clears it.");
                },
                action = Flight.GameControls.ResetToDefaults,
                extra = BindingRow.Header,
            });
            foreach (var row in Flight.GameControls.Rows)
                list.Add(new OptionDef { id = "bind_" + row.id, page = OptionPage.Bindings, kind = OptionKind.Binding, label = row.label, control = row,
                                         visible = row.visible });   // rows only one flight style reads
        }

        /// <summary>All()'s Options > Gameplay rows.</summary>
        /// <summary>The "Game experience" row's choices, in Settings.Experience* order (Custom last; MainMenu's welcome too).</summary>
        public static string[] ExperienceNames() => new[]
        {
            X("experienceOriginal", "Original"), X("experienceCosmetic", "Cosmetic"), X("experienceRemake", "Remake"), X("presetCustom", "Custom"),
        };

        static string[] ScopedExperienceNames() => new[]
        {
            X("experienceOriginal", "Original"), X("experienceRemake", "Remake"), X("presetCustom", "Custom"),
        };

        static void AddGameplay(List<OptionDef> list)
        {
            var ammoCargo = Toggle("mountedAmmoCargo", OptionPage.Gameplay,
                () => X("mountedAmmoCargo", "Mounted ammunition reserves cargo space"),
                () => Settings.MountedAmmoCargo, value => Settings.MountedAmmoCargo = value);
            ammoCargo.description = () => X("mountedAmmoCargoHelp", "Save rule. Every 100 mounted secondary rounds reserve one tonne, rounded up. Existing ammunition is kept. Shared games use the host’s rule.");
            list.Add(SessionRule(ammoCargo));
            var hullEmp = Toggle("hullEmpResistance", OptionPage.Gameplay,
                () => X("hullEmpResistance", "Hull-based EMP resistance"),
                () => Settings.HullEmpResistance, value => Settings.HullEmpResistance = value);
            hullEmp.description = () => X("hullEmpResistanceHelp", "Save rule. NPC EMP capacity is at least 30% of hull and armor strength. Stronger pools recover faster. Shared games use the host’s rule. Mod-authored EMP resistance also applies.");
            list.Add(SessionRule(hullEmp));
            // Remake: free flight after EVERSPACE 2 (Settings.FlightStyle, FlightModel.StepFree) and (2026-11-11) Chorus's
            // (FlightModel.StepChorus); each switches the key layout too. Original = the original's flight and key layout,
            // untouched (FlightStyles' order: Original, Free, Chorus).
            var freeFlight = Choice("flightStyle", OptionPage.Gameplay, () => X("flightStyle", "Flight style"), true,
                () => new[] { StyleName(FlightStyles.Original), StyleName(FlightStyles.Free), StyleName(FlightStyles.Chorus), StyleName(FlightStyles.ViewAim) },
                () => Settings.FlightStyle, i => Settings.FlightStyle = i);
            freeFlight.description = () => (FlightStyles.Forced ? FlightStyleForcedNote() + " " : "") + X("flightStyleHelp", "Free flight: W / S thrust, A / D strafe, Space / Ctrl up and down, Q / E roll, Shift boost, Z dampeners. Own key layout.")
                + " " + X("flightStyleChorusHelp", "Chorus: W flies on at full speed, S brakes, Shift boosts, hold Space to drift, A / D dodge. Own key layout.")
                + " " + X("flightStyleViewAimHelp", "View aim: the mouse turns the view, and the ship turns its crosshair into the blue circle in the middle of the screen; W / S raise and lower the throttle (0-100 %), Shift boosts, A / D strafe. Own key layout.")
                // Remake: free flight's touch layout (TouchControlsFreeFlight), on a touch device.
                + (Application.isMobilePlatform || InputMode.Current == InputKind.Touch
                    ? " " + X("flightStyleTouchHelp", "Touch: the stick thrusts and strafes, drag the screen (or the held fire button) to aim, the buttons beside the stick go up, down and switch the dampeners; the ship rolls itself level.")
                    : "");
            list.Add(freeFlight);
            // Remake (#354's turret aiming, behind a switch 2026-11-19; Settings.TurretLeadAim, TurretAim, TurretTargeting).
            var turretLead = Toggle("turretLeadAim", OptionPage.Gameplay, () => X("turretLeadAim", "Turrets lead moving targets"),
                () => Settings.TurretLeadAim, v => Settings.TurretLeadAim = v);
            turretLead.description = () => X("turretLeadAimHelp", "Turrets (yours, sentry guns and the NPCs') turn straight onto their target, fire only when on it and aim where it will be when the shot arrives. Off: the original's turrets.");
            list.Add(turretLead);
            // Remake (#336 / #302, behind a switch 2026-11-19; Settings.RemakeFreeLook, FreeLookCamera, CombatRadar).
            var remakeFreeLook = Toggle("remakeFreeLook", OptionPage.Gameplay, () => X("remakeFreeLook", "Remake free look"),
                () => Settings.RemakeFreeLook, v => Settings.RemakeFreeLook = v);
            remakeFreeLook.description = () => X("remakeFreeLookHelp", "Free look zooms out more than three times as far, and locks onto the ship nearest the middle of the view instead of your ship's crosshair. Off: the original's free look.");
            list.Add(remakeFreeLook);
            // Remake (the user's request, 2026-11-04): Original / Cosmetic / Remake set the experience options at once
            // (Settings.ApplyExperience); the row shows the one they match, else Custom (picking Custom sets nothing). Every
            // row below reads off (or its first choice) = the original game.
            list.Add(Choice("gameplayExperience", OptionPage.Gameplay, () => X("gameplayExperience", "Gameplay Experience"), true,
                ScopedExperienceNames, () => Settings.CurrentScopedExperience(false), i => Settings.ApplyScopedExperience(false, i),
                () => X("gameplayExperienceHelp", "Original or Remake gameplay settings, independently of cosmetics.")));
            // The original's fly-past camera, as a "skip" so that off is the original (Settings.LaunchCamera).
            list.Add(Choice("presentationPreset", OptionPage.Gameplay, () => X("presentationPreset", "Presentation preset"), false,
                () => new[] { X("presentationFast", "Fast"), X("presentationFancy", "Fancy") },
                () => Settings.CurrentPresentationPreset, Settings.ApplyPresentationPreset,
                () => X("presentationPresetHelp", "Sets camera sequences, dialogue and map animation speed.")));
            var skipLaunch = Toggle("launchCamera", OptionPage.Gameplay, () => X("skipLaunchCamera", "Skip launch and arrival camera"),
                () => !Settings.LaunchCamera, v => Settings.LaunchCamera = !v);
            skipLaunch.description = () => X("skipLaunchCameraHelp", "Straight to the chase camera when you launch or arrive. Off: a camera watches your ship fly past, as in the original.");
            list.Add(skipLaunch);
            // Remake, experimental (the user's request, 2026-11-15; World.OrbitScale): the orbit's structures at 1x..6x, the
            // orbit grown around them. Single player only; read when an orbit is built.
            list.Add(Choice("stationScale", OptionPage.Gameplay, () => X("stationScale", "Station scale (experimental)"), false,
                () => World.OrbitScale.Choices.Select(c => c <= 1f ? X("stationScaleOriginal", "Original") : c.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "×").ToArray(),
                () => Mathf.Max(0, System.Array.IndexOf(World.OrbitScale.Choices, Settings.StationScale)), i => Settings.StationScale = World.OrbitScale.Choices[i],
                () => X("stationScaleHelp", "Stations, jumpgates and other structures are bigger, and the orbit around them grows with them. Shown from the next orbit on. Single player only.")));
            // Remake, experimental (the user's request, 2026-12-12; World.HyperJump): the planet jump as one seamless flight. On
            // Cosmetics > Presentation (OptionsOrganization; on in Fast and Fancy), its voice on Sound > Effects (a contributor's review).
            var seamlessJump = Toggle("seamlessPlanetJump", OptionPage.Gameplay, () => X("seamlessPlanetJump", "Seamless planet travel (experimental)"),
                () => Settings.SeamlessPlanetJump, v => Settings.SeamlessPlanetJump = v);
            seamlessJump.description = () => X("seamlessPlanetJumpHelp", "A jump to another planet is one flight with no loading: the hyperdrive spools up, space warps as the ship accelerates, and it slows into the next orbit within 8 seconds. In multiplayer too; story and mission arrivals keep the original jump.");
            list.Add(seamlessJump);
            // Remake (the user's request, 2026-12-18; World.WormholeView): the wormholes' look and ride, a change shows at once.
            list.Add(Choice("seamlessWormhole", OptionPage.Gameplay, () => X("seamlessWormhole", "Wormhole"), false,
                () => new[] { X("seamlessWormholeOriginal", "Original"), X("seamlessWormholeRemastered", "Remastered, seamless") },
                () => Settings.SeamlessWormhole ? 1 : 0, i => Settings.SeamlessWormhole = i == 1,
                () => X("seamlessWormholeHelp", "Remastered: a sphere of bent space. Fly in, and a few seconds through its tunnel you come out in the other system with no loading. Original: the 2010 model and a cut to the next place. The story is the same either way.")));
            var seamlessVoice = Toggle("seamlessJumpVoice", OptionPage.Sound, () => X("seamlessJumpVoice", "Seamless travel: hyperdrive voice"),
                () => Settings.SeamlessJumpVoice, v => Settings.SeamlessJumpVoice = v);
            seamlessVoice.description = () => X("seamlessJumpVoiceHelp", "The ship computer says \"Activating hyperdrive\" as a seamless planet jump starts.");
            seamlessVoice.enabled = () => Settings.SeamlessPlanetJump;
            list.Add(seamlessVoice);
            list.Add(Toggle("hangarFlights", OptionPage.Gameplay, () => X("hangarFlights", "Hangar arrival and take-off"),
                () => Settings.HangarFlights, v => Settings.HangarFlights = v));
            list.Add(Toggle("collisionDamage", OptionPage.Gameplay, () => X("collisionDamage", "Collision damage"),
                () => Settings.CollisionDamage, v => Settings.CollisionDamage = v));
            var storyStep = Toggle("showStoryStep", OptionPage.Gameplay, () => X("showStoryStep", "Show story step"),
                () => Settings.ShowStoryStep, v => Settings.ShowStoryStep = v);
            storyStep.description = () => X("showStoryStepHelp", "The current story step at the bottom right, for bug reports.");
            list.Add(storyStep);
            AddSpeedrun(list);
            // The original's crate markers, as a "hide" so that off is the original (Settings.DyingCargoMarkers).
            var dyingCargo = Toggle("dyingCargoMarkers", OptionPage.Gameplay, () => X("hideSalvageMarkers", "Hide salvage markers on dying ships"),
                () => !Settings.DyingCargoMarkers, v => Settings.DyingCargoMarkers = !v);
            dyingCargo.description = () => X("hideSalvageMarkersHelp", "A dying ship with cargo shows no container markers before it explodes. Off: it does, as in the original.");
            list.Add(dyingCargo);
            var cloakLoses = Toggle("cloakLosesPursuers", OptionPage.Gameplay, () => X("cloakLosesPursuers", "Cloak shakes off pursuers"),
                () => Settings.CloakLosesPursuers, v => Settings.CloakLosesPursuers = v);
            cloakLoses.description = () => X("cloakLosesPursuersHelp", "While you're cloaked, enemies fly to where they last saw you, then return to patrol.");
            list.Add(SessionRule(cloakLoses));
            var empCloak = Toggle("empBreaksCloak", OptionPage.Gameplay, () => X("empBreaksCloak", "EMP breaks cloaks"),
                () => Settings.EmpBreaksCloak, v => Settings.EmpBreaksCloak = v);
            empCloak.description = () => X("empBreaksCloakHelp", "An EMP hit drops a cloak at once, also one still charging.");
            list.Add(SessionRule(empCloak));
            var autoInjector = Toggle("autoShieldInjection", OptionPage.Gameplay, () => X("autoShieldInjection", "Automatically activate Phoenix SIS"),
                () => Settings.AutoShieldInjection, v => Settings.AutoShieldInjection = v);
            autoInjector.description = () => X("autoShieldInjectionHelp", "Automatically uses Phoenix SIS when the shield is empty. The manual control works in either mode.");
            list.Add(autoInjector);
            var bombArming = Toggle("bombArming", OptionPage.Gameplay, () => X("bombArming", "Bomb arming distance"),
                () => Settings.BombArming, v => Settings.BombArming = v);
            bombArming.description = () => X("bombArmingHelp", "Bombs only go off on contact after flying 100 m, so a ship near your nose can't set one off at launch. Off: as in the original.");
            list.Add(bombArming);
            var ownBlast = Toggle("ownBlastDamage", OptionPage.Gameplay, () => X("ownBlastDamage", "Your own blasts hurt you"),
                () => Settings.OwnBlastDamage, v => Settings.OwnBlastDamage = v);
            ownBlast.description = () => X("ownBlastDamageHelp", "Your bombs, mines and shock blasts damage your own ship when you are too close, on every difficulty. Off: only on Extreme, as in the original.");
            list.Add(ownBlast);
            var spread = Toggle("spreadSecondaries", OptionPage.Gameplay, () => X("spreadSecondaries", "Missiles on several hardpoints"),
                () => Settings.SpreadSecondaries, v => Settings.SpreadSecondaries = v);
            spread.description = () => X("spreadSecondariesHelp", "One kind of missile can go on more than one secondary hardpoint; the rounds are shared and fired from each in turn. Off: one per ship, as in the original. Single player.");
            list.Add(spread);
            var targetLead = Toggle("targetLead", OptionPage.Gameplay, () => X("targetLead", "Target lead mark"),
                () => Settings.TargetLead, v => Settings.TargetLead = v);
            targetLead.description = () => X("targetLeadHelp", "A small mark shows where to aim so your primary weapons hit the locked ship as it moves. Off: aim by eye, as in the original.");
            list.Add(targetLead);
            var autocomplete = Toggle("blueprintAutocomplete", OptionPage.Gameplay, () => X("blueprintAutocomplete", "Blueprint autocomplete"),
                () => Settings.BlueprintAutocomplete, v => Settings.BlueprintAutocomplete = v);
            autocomplete.inGameOnly = true;
            autocomplete.visible = () => !NetSession.SessionGame;
            autocomplete.description = () => X("blueprintAutocompleteHelp", "Pay credits to supply missing blueprint ingredients where autocomplete is allowed.");
            list.Add(autocomplete);
            var smartTargeting = Toggle("smarterNpcTargeting", OptionPage.Gameplay, () => X("smarterNpcTargeting", "Smarter NPC targeting"),
                () => Settings.SmarterNpcTargeting, v => Settings.SmarterNpcTargeting = v);
            smartTargeting.description = () => X("smarterNpcTargetingHelp", "Enemy fighters spread over nearby targets instead of all going for you.");
            list.Add(SessionRule(smartTargeting));
            // Remake (players' requests): harder fighters, off by default (the original's rules), session rules.
            var npcMissiles = Toggle("npcMissiles", OptionPage.Gameplay, () => X("npcMissiles", "Enemy fighters fire missiles"),
                () => Settings.NpcMissiles, v => Settings.NpcMissiles = v);
            npcMissiles.description = () => X("npcMissilesHelp", "Some fighters carry rockets or missiles matching your rank: a quarter on Normal, half on Hard, three quarters on Extreme, none on Easy. Off: only the Most Wanted ships carry them, as in the original.");
            list.Add(SessionRule(npcMissiles));
            // Remake (Data.Crew, the user's wish): a dead crew pilot's hold as crates, half of it, or none.
            list.Add(Choice("crewCargoDrop", OptionPage.Gameplay, () => X("crewCargoDrop", "Crew cargo on death"), true,
                () => new[] { X("crewCargoAll", "All as crates"), X("crewCargoHalf", "Half as crates"), X("crewCargoNone", "Destroyed") },
                () => Settings.CrewCargoDrop, i => Settings.CrewCargoDrop = i,
                () => X("crewCargoDropHelp", "What a crew pilot's hold does when they die: it drops as crates where they died, half of it does, or it is lost with them.")));
            var npcShields = Toggle("npcShields", OptionPage.Gameplay, () => X("npcShields", "Enemy shields"),
                () => Settings.NpcShields, v => Settings.NpcShields = v);
            npcShields.description = () => X("npcShieldsHelp", "Fighters get a shield of a third of their hull that recharges in 20 seconds. Off: hull only, as in the original.");
            list.Add(SessionRule(npcShields));
            var systemScaling = Toggle("systemScaling", OptionPage.Gameplay, () => X("systemScaling", "Enemies by system danger"),
                () => Settings.SystemScaling, v => Settings.SystemScaling = v);
            systemScaling.description = () => X("systemScalingHelp", "Enemies are as strong as their system is dangerous, not as your level: Secure systems stay easy, Dangerous ones are deadly early on but drop better loot. Missions and the story keep your level. Off: enemies grow with you, as in the original.");
            list.Add(SessionRule(systemScaling));
            // Remake (the GoF3 roadmap's G6; ES2's 2026-11-06): GoF2's fighters, or Galaxy on Fire 3's / EVERSPACE 2's for the mods'
            // hulls that ask for them or for every one (Settings.NpcDogfight, Flight.Gof3Dogfight, Flight.Es2Dogfight).
            list.Add(SessionRule(Choice("npcDogfight", OptionPage.Gameplay, () => X("npcDogfight", "NPC dogfighting"), true,
                () => new[] { X("npcDogfightOriginal", "Original"), X("npcDogfightModHullsOwn", "Mod hulls' own"), X("npcDogfightAll", "GoF3 for all"),
                              X("npcDogfightEs2All", "ES2 for all") },
                () => Settings.NpcDogfight, i => Settings.NpcDogfight = i,
                () => X("npcDogfightHelp2", "GoF3: attack runs, veering off, tailing you, barrel rolls on hits. ES2: runs past you, gaining distance, evading when tailed, fleeing when nearly dead."))));
            var smepFighterAi = Toggle("smepFighterAi", OptionPage.Gameplay, () => X("smepFighterAi", "SMEP 6DOF fighter AI"),
                () => Settings.SmepFighterAi, v => Settings.SmepFighterAi = v);
            smepFighterAi.description = () => X("smepFighterAiHelp", "Eligible NPC fighters use native six-axis combat and their hull's flight tuning. Mobile players in smaller ships keep the fallback combat behavior. Applies to newly spawned fighters.");
            list.Add(SessionRule(smepFighterAi));
            var npcActivity = Toggle("npcActivityEnabled", OptionPage.Gameplay, () => X("npcActivityEnabled", "A-Life simulation"),
                () => Settings.NpcActivityEnabled, v => Settings.NpcActivityEnabled = v);
            npcActivity.description = () => X("npcActivityHelp", "Persistent NPC traffic and lounge jobs based on local conditions. Traffic changes when you next enter an orbit. In multiplayer, the host decides.");
            list.Add(SessionRule(npcActivity));
            // Remake (2026-11-06): EVERSPACE 2's aim (Settings.Es2Aiming, Flight.Es2Aim / Es2Director), apart from the dogfighting.
            var es2Aiming = Toggle("es2Aiming", OptionPage.Gameplay, () => X("es2Aiming", "EVERSPACE 2 NPC aiming"),
                () => Settings.Es2Aiming, v => Settings.Es2Aiming = v);
            es2Aiming.description = () => X("es2AimingHelp", "NPCs lead their shots, re-aiming faster on higher difficulties; of a crowd on you only a few shoot at once. Off: as in the original.");
            list.Add(SessionRule(es2Aiming));
            // Remake (2026-11-06): EVERSPACE 2's physics flight for NPC ships (Settings.Es2NpcFlight, Flight.Es2NpcFlight).
            var es2Flight = Toggle("es2NpcFlight", OptionPage.Gameplay, () => X("es2NpcFlight", "EVERSPACE 2 NPC flight"),
                () => Settings.Es2NpcFlight, v => Settings.Es2NpcFlight = v);
            es2Flight.description = () => X("es2NpcFlightHelp", "NPC ships fly with momentum, ease out of turns and steer round asteroids and stations. Off: as in the original.");
            list.Add(SessionRule(es2Flight));
            // Remake (players' report: fighters hard to hit since the mesh collision): every hull's real shape, the flyable ships
            // on the original's hit cube, or the original's volumes everywhere (Settings.ShipCollision, Flight.HullCollision.Mode).
            list.Add(SessionRule(Choice("shipCollision", OptionPage.Gameplay, () => X("shipCollision", "Ship collision"), true,
                () => new[] { X("shipCollisionOriginal", "Original"), X("shipCollisionMixed", "Mixed"), X("shipCollisionExact", "Exact shape") },
                () => SessionRules.CollisionOriginal - Settings.ShipCollision, i => Settings.ShipCollision = SessionRules.CollisionOriginal - i,   // the original first
                () => X("shipCollisionHelp", "Exact: real shapes everywhere. Mixed: fighters use boxes, big ships keep real shapes. Original: boxes and spheres."))));
            // Remake (players' wish, Discord 2026-10-18; TrafficPlan.Build): now and then a derelict freighter to hack.
            var kaamoGear = Toggle("kaamoKeepsEquipment", OptionPage.Gameplay, () => X("kaamoKeepsEquipment", "Stored ships keep their equipment"),
                () => Settings.KaamoKeepsEquipment, v => Settings.KaamoKeepsEquipment = v);
            kaamoGear.description = () => X("kaamoKeepsEquipmentHelp", "A ship parked in the Kaamo Club keeps its weapons and equipment.");
            list.Add(SessionRule(kaamoGear));
            var kaamoUi = Toggle("kaamoSpecialUiFeatures", OptionPage.Gameplay, () => X("kaamoSpecialUiFeatures", "Kaamo special UI features"),
                () => Settings.KaamoSpecialUiFeatures, v => Settings.KaamoSpecialUiFeatures = v);
            kaamoUi.description = () => X("kaamoSpecialUiFeaturesHelp", "Free search, sorting, a Ships tab and stored-ship markers for Kaamo Club owners. Independent of VIP membership.");
            list.Add(kaamoUi);
            // Remake (PR #282): the shop's and storage's item order (Hangar.ShopItems); off = the original's, by item number.
            var shopOrder = Toggle("shopByCategory", OptionPage.Gameplay, () => X("shopByCategory", "Sort the shop by category"),
                () => Settings.ShopByCategory, v => Settings.ShopByCategory = v);
            shopOrder.description = () => X("shopByCategoryHelp", "The shop and storage list items by category, subtype and tech level; beam lasers and manual/automatic turrets stay together. Off: by item number, as in the original.");
            list.Add(shopOrder);
            // #28: the Informer mission's rule for other ships dying after the spy; off = the original's.
            // The remake's smarter lock; off = the original's (Settings.OriginalTargetLock).
            var smartLock = Toggle("targetLock", OptionPage.Gameplay, () => X("smartTargetLock", "Smart target lock"),
                () => !Settings.OriginalTargetLock, v => Settings.OriginalTargetLock = !v);
            smartLock.description = () => X("smartTargetLockHelp", "Hostile ships first, then the one nearest the crosshair. Off: the first ship in the box, as in the original.") + " "
                      + X("targetLockBeams", "Beam lasers then aim only at hostiles or your lock.") + " "
                      + X("targetLockAsteroids", "Asteroids: the one under the crosshair first.") + " "
                      + X("targetLockUnlock", "Unlock target (U) drops the lock; on touch, tap the lock plate.") + " "
                      + X("targetLockTractor", "Ships can be locked while the tractor beam pulls.");
            list.Add(smartLock);
            // Remake (players' suggestion): the Smart lock's hold on an enemy, its own option (CombatRadar, TargetLockRules).
            var keepEnemy = Toggle("keepEnemyLock", OptionPage.Gameplay, () => X("keepEnemyLock", "Keep enemy lock"),
                () => Settings.KeepEnemyLock, v => Settings.KeepEnemyLock = v);
            keepEnemy.description = () => X("keepEnemyLockHelp", "While an enemy is locked, passing neutral or friendly ships can't take the lock.");
            keepEnemy.enabled = () => !Settings.OriginalTargetLock;
            list.Add(keepEnemy);
            // Remake mods: NPC fighters in the mods' ships of their race (Modding.ModTraffic).
            list.Add(Choice("modShipTraffic", OptionPage.Gameplay, () => X("modShipTraffic", "Mod ships in traffic"), true,
                () => new[] { X("modShipTrafficOff", "Off"), "10 %", "25 %", "50 %" },
                () => Settings.ModShipTraffic, i => Settings.ModShipTraffic = i,
                () => X("modShipTrafficHelp", "How often NPC fighters fly your mods' ships; their hulls and guns stay the game's.")));
            list.Add(Choice("randomEncounters", OptionPage.Gameplay, () => X("randomEncounters", "Random encounters"), true,
                () => new[] { X("modShipTrafficOff", "Off"), X("encountersRare", "Rare"), X("encountersNormal", "Normal"), X("encountersOften", "Often") },
                () => Settings.RandomEncounters, i => Settings.RandomEncounters = i,
                () => X("randomEncountersHelp", "Now and then, when you are on no mission, something happens to you: in space or in the station's hangar and bar. In multiplayer the host's setting counts.")));
            // Remake (a player's suggestion, Discord 2026-11-14 "New wanted individuals"; Data.WantedHunt).
            var wantedRework = Toggle("wantedRework", OptionPage.Gameplay, () => X("wantedRework", "Reworked Most Wanted"),
                () => Settings.WantedRework, v => Settings.WantedRework = v);
            wantedRework.description = () => X("wantedReworkHelp", "Most Wanted criminals get a threat level from Minor to Extremely dangerous: tougher hulls and shields, no single hit takes more than a share of their hull, more escorts and better loot. Badly hurt, they try to jump away and come back stronger with a higher bounty. Once a board's criminals are dealt with (in free play from the start), new ones take their place. Off: the original's Most Wanted.");
            list.Add(wantedRework);
            list.Add(Toggle("autoAdvance", OptionPage.Gameplay, () => X("autoPlayDialogue", "Auto-play dialogue"),
                () => Settings.AutoAdvanceDialogue, v => Settings.AutoAdvanceDialogue = v));
            list.Add(Toggle("animatedDialogue", OptionPage.Gameplay, () => X("animatedDialogue", "Animated dialogue"),
                () => Settings.AnimatedDialogue, v => Settings.AnimatedDialogue = v));
            // Remake: a conversation in flight doesn't pause the game (Navigation.ConversationRuns; the story level holds).
            list.Add(Toggle("playOnInConversations", OptionPage.Gameplay, () => X("playOnInConversations", "Game runs in conversations"),
                () => Settings.PlayOnInConversations, v => Settings.PlayOnInConversations = v));
            // Remake (Navigation.SetFastForward): single player's held fast-forward as the original's time speedup or as
            // multiplayer's cruise, where only your ship speeds up.
            list.Add(Choice("fastForwardMode", OptionPage.Gameplay, () => X("fastForwardMode", "Fast-forward"), true,
                () => new[] { X("fastForwardTime", "Time speedup"), X("fastForwardCruise", "Ship cruise") },
                () => Settings.FastForwardCruise ? 1 : 0, i => Settings.FastForwardCruise = i == 1,
                () => X("fastForwardModeHelp", "Time speedup: the whole game runs 5x while you hold it. Ship cruise: only your ship flies 5x as fast, everything else keeps its pace, as in multiplayer.")));
            var hostileFastForward = Toggle("hostileAutopilotFastForward", OptionPage.Gameplay,
                () => X("hostileAutopilotFastForward", "Time speedup near hostiles"),
                () => Settings.HostileAutopilotFastForward, v => Settings.HostileAutopilotFastForward = v);
            hostileFastForward.description = () => X("hostileAutopilotFastForwardHelp",
                "Allows time speedup on autopilot despite hostile radar contacts. Has no effect while Ship cruise is selected; its value is kept for Time speedup. Other restrictions still apply. Not available in multiplayer or co-op.");
            hostileFastForward.enabled = () => !NetSession.Active && !Settings.FastForwardCruise;
            list.Add(hostileFastForward);
            // Remake (Discord, 2026-11-04; SystemJump.DockToStream): the autopilot takes the jumpgate toward a set destination
            // without the gate's "Travel to this station?".
            var informer = Toggle("informerRule", OptionPage.Gameplay, () => X("lenientInformer", "Lenient informer missions"),
                () => !Settings.InformerOriginalRule, v => Settings.InformerOriginalRule = !v);
            informer.description = () => X("lenientInformerHelp", "Once the spy is dead, other kills no longer fail the mission.");
            list.Add(SessionRule(informer));
            var autoJumpgate = Toggle("autoJumpgate", OptionPage.Gameplay, () => X("autoJumpgate", "Autopilot takes jumpgates"),
                () => Settings.AutoJumpgate, v => Settings.AutoJumpgate = v);
            autoJumpgate.description = () => X("autoJumpgateHelp", "With a destination set, the autopilot flies through the jumpgate toward it without asking. Off: the gate asks first, as in the original.");
            list.Add(autoJumpgate);
            // Remake (Shop.SlipstreamOff): the base game's Khador Slipstream, the cruise drive that also flies between the systems.
            // The key and controller button hints everywhere: the flight HUD, the menus' prompt bars, the station, the star map,
            // Inspect ship and Action Freeze (it was "Button hints in flight", though the menus' bars read it too).
            var inputHints = Toggle("inputHints", OptionPage.Gameplay, () => X("inputHints", "Button hints"),
                () => Settings.InputHints, v => Settings.InputHints = v);
            inputHints.description = () => X("inputHintsHelp", "Shows which keys and controller buttons do what, in flight, in the menus and in the station.");
            list.Add(inputHints);
            // Remake (the user's wish): the player's level and XP line in the station and the level-up notices, on by default.
            var showLevel = Toggle("showPlayerLevel", OptionPage.Gameplay, () => X("showPlayerLevel", "Show level and XP"),
                () => Settings.ShowPlayerLevel, v => Settings.ShowPlayerLevel = v);
            showLevel.description = () => X("showPlayerLevelHelp", "Your level and the XP to the next one in the station, and a notice at each new level. The Status window always shows them.");
            list.Add(showLevel);
            // Remake multiplayer (the user's request 2026-11-29): the other players' chat on the flight radio.
            var chatRadio = Toggle("chatOnRadio", OptionPage.Gameplay, () => X("chatOnRadio", "Chat on the radio"),
                () => Settings.ChatOnRadio, v => Settings.ChatOnRadio = v);
            chatRadio.description = () => X("chatOnRadioHelp", "In multiplayer flight, what the pilots in your orbit, your squad and your faction say (and whispers) also comes in over the radio with their face.");
            list.Add(chatRadio);
            // Remake (#171, a player's request): the hint rows' own size, apart from the Interface and Text sizes.
            var hintScale = Choice("hintScale", OptionPage.Gameplay, () => X("hintScale", "Button hint size"), false,
                () => System.Array.ConvertAll(HintScaleSteps, p => p + " %"),
                () => Mathf.Max(0, System.Array.IndexOf(HintScaleSteps, Settings.HintScalePercent)), i => Settings.HintScalePercent = HintScaleSteps[Mathf.Clamp(i, 0, HintScaleSteps.Length - 1)],
                () => X("hintScaleHelp", "Sizes the key and controller button hints in flight, in the station and on the star map, apart from the interface and text sizes."));
            list.Add(hintScale);
            // Remake (immersion): the flight HUD's markings Full / Minimal / Off (FlightHud); also the "Toggle HUD" key (F1).
            list.Add(Choice("hudMode", OptionPage.Gameplay, () => X("hudMode", "Flight HUD"), true,
                () => new[] { X("hudFull", "Full"), X("hudMinimal", "Minimal"), X("hudOff", "Off") },
                () => Settings.HudMode, i => Settings.HudMode = i,
                () => X("hudModeHelp", "Minimal: crosshair, prompts and messages only. Off: messages only. F1 switches it in flight.")));
            // Remake (docs/UI-DESIGN.md "HUD"): the flight HUD's own size and opacity, apart from the menus' Interface size.
            list.Add(Choice("hudScale", OptionPage.Gameplay, () => X("hudScale", "HUD size"), false,
                () => System.Array.ConvertAll(HudScaleSteps, p => p + " %"),
                () => Mathf.Max(0, System.Array.IndexOf(HudScaleSteps, Settings.HudScalePercent)), i => Settings.HudScalePercent = HudScaleSteps[Mathf.Clamp(i, 0, HudScaleSteps.Length - 1)],
                () => X("hudScaleHelp", "Sizes the flight HUD without changing the menus.")));
            list.Add(Choice("hudOpacity", OptionPage.Gameplay, () => X("hudOpacity", "HUD opacity"), false,
                () => System.Array.ConvertAll(HudOpacitySteps, p => p + " %"),
                () => Mathf.Max(0, System.Array.IndexOf(HudOpacitySteps, Settings.HudOpacityPercent)), i => Settings.HudOpacityPercent = HudOpacitySteps[Mathf.Clamp(i, 0, HudOpacitySteps.Length - 1)],
                () => X("hudOpacityHelp", "How solid the HUD markings are; messages and menus stay opaque.")));
            list.Add(Choice("systemMapAnimationSpeed", OptionPage.Gameplay,
                () => X("systemMapAnimationSpeed", "Map animation speed"), true,
                () => new[] { "1×", "2×", "4×" },
                () => Settings.SystemMapAnimationSpeed == 4 ? 2 : Settings.SystemMapAnimationSpeed == 2 ? 1 : 0,
                i => Settings.SystemMapAnimationSpeed = 1 << Mathf.Clamp(i, 0, 2),
                () => X("systemMapAnimationSpeedHelp", "Speeds up opening and closing systems and Full Map without changing simulation time. At ×2 and ×4, zoom sounds are muted.")));
            // Remake (players' request): a far ship's marker that leaves the ship in view, and its distance (CombatView,
            // FarShipMarkers).
            list.Add(Choice("farShipMarkers", OptionPage.Gameplay, () => X("farShipMarkers", "Far ship markers"), true,
                () => new[] { X("farMarkerOriginal", "Original"), X("farMarkerRing", "Ring"), X("farMarkerSmallDot", "Small dot") },
                () => Settings.FarShipMarkers, i => Settings.FarShipMarkers = i,
                () => X("farShipMarkersHelp", "How a distant ship is marked: a dot over it, a hollow ring, or a small dot above it.")));
            var markerDistance = Toggle("markerDistance", OptionPage.Gameplay, () => X("markerDistance", "Distance on ship markers"),
                () => Settings.MarkerDistance, v => Settings.MarkerDistance = v);
            markerDistance.description = () => X("markerDistanceHelp", "Shows the distance under every distant ship's marker.");
            list.Add(markerDistance);
            // Remake (the user, 2026-11-03): the systems' distances while the Khador Slipstream flies between them.
            var interstellarDistance = Toggle("interstellarDistance", OptionPage.Gameplay, () => X("interstellarDistance", "Distances between the systems"),
                () => Settings.InterstellarDistance, v => Settings.InterstellarDistance = v);
            interstellarDistance.description = () => X("interstellarDistanceHelp", "Shows how far each system is while the Khador Slipstream flies between them.");
            list.Add(interstellarDistance);
            // Remake: Discord Rich Presence (DiscordPresence), desktop only.
            if (!Application.isMobilePlatform)
                list.Add(Toggle("discordPresence", OptionPage.Gameplay, () => X("discordPresence", "Show what I'm doing in Discord"),
                    () => Settings.DiscordPresence, v => Settings.DiscordPresence = v));
            // Modified: the text language in a running game's menus too (the main menu has its own language buttons, which
            // this row stands in for; the same list, LanguageTables.Offered). Loading the table raises Localization.Changed,
            // which the station menu and the flight HUD re-label themselves on, so it applies without leaving the game.
            var language = Choice("language", OptionPage.Language, () => Localization.Get(0), false,
                () => LanguageTables.Offered.Select(l => l.name).ToArray(),
                () => Array.IndexOf(LanguageTables.Offered.Select(l => l.code).ToArray(), Settings.Language) is var li && li >= 0 ? li : 0,
                i => SetLanguage(LanguageTables.Offered[Mathf.Clamp(i, 0, LanguageTables.Offered.Length - 1)].code));
            language.inGameOnly = true;
            list.Add(language);
            // Remake mods: the gameplay settings of the mods that are on (gameoptions.json "setting": true), only while they are.
            foreach (var m in Modding.ModGameOptions.GameplaySettings())
            {
                var def = m;
                var row = Toggle("mod:" + def.Key, OptionPage.Gameplay, () => def.Name, () => Modding.ModGameOptions.Setting(def), v => Modding.ModGameOptions.SetSetting(def, v));
                if (def.Description.Length > 0) row.description = () => def.Description;
                list.Add(row);
            }
            // Remake: the testing tools (Cheats.Unlocked), also opened by F10, LB + RB or three fingers on the main menu.
            var debug = Toggle("debugTools", OptionPage.Gameplay, () => X("debugTools", "Debug tools"), () => Cheats.Unlocked, v => Cheats.Unlocked = v);
            debug.description = () => X("debugToolsHelp", "A Debug button in the main menu and a Debug page in the pause and station menus.");
            debug.visible = () => Cheats.Allowed;   // not in a multiplayer session that doesn't allow the Debug menu
            list.Add(debug);
            // Remake (a player's request): the saves also kept in a folder the player picks, for file managers and sync tools
            // (Data.SaveFolder); main menu only: no game is loaded there. The main menu runs the choice (SaveFolderPressed).
            if (SaveFolder.Supported)
                list.Add(new OptionDef
                {
                    id = "saveFolder", page = OptionPage.Gameplay, kind = OptionKind.Button, menuOnly = true,
                    label = () => string.Format(X("saveFolder", "Save folder: {0}"),
                        SaveFolder.Chosen ? SaveFolder.DisplayName : X("saveFolderDefault", "this device only")),
                    description = () => SaveFolder.LastProblem != null
                        ? string.Format(X("saveFolderUnreachable", "Can't reach the folder ({0}). Saves stay here and sync when it's back."), SaveFolder.LastProblem)
                        : X("saveFolderHelp", "Also keeps your saves in a folder you choose, for sync tools and other devices."),
                    action = () => SaveFolderPressed?.Invoke(),
                });
        }

        // Owner follow-up (#311): save-bind Kaamo stacking/limit, content, travel/simulation, informer rules, difficulty
        // and future economy/balance profiles. Preserve purchased upgrade levels in migrations. Autocomplete and
        // combat/AI need UI separation but are not requested as mandatory save-bound rules. Stored equipment is QoL.
        static void SplitGameplay(List<OptionDef> list) => OrganizeGameplay(list);
    }
}
