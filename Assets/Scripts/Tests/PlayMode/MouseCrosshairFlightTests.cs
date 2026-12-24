// MouseCrosshairFlightTests.cs
// Mouse steering in a real orbit with a real Input System mouse (docs/notes/input.md "Mouse steering"): in Original flight
// the mouse carries the crosshair itself, as in the original (PlayerEgo::update's crosshairPos), the ship keeps turning
// while it is off centre and the dot marks the nose; Free flight keeps its virtual joystick, the autopilot the nose.

using System.Collections;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.UI;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GoF2Remake.Tests
{
    [Category("Smoke")]
    public class MouseCrosshairFlightTests : PlayModeTest
    {
        Mouse mouse;
        InputSettings.BackgroundBehavior background;
        InputSettings.EditorInputBehaviorInPlayMode editorInput;
        int style;
        bool steering, aim;
        float sensitivity;

        [SetUp]
        public void UseTestMouse()
        {
            background = InputSystem.settings.backgroundBehavior;
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            mouse = InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            style = Settings.FlightStyle; steering = Settings.MouseSteering; aim = Settings.MouseAim; sensitivity = Settings.MouseSensitivity;
            Settings.FlightStyle = FlightStyles.Original;
            Settings.MouseSteering = true;
            Settings.MouseAim = false;
            Settings.MouseSensitivity = 1f;
        }

        [TearDown]
        public void RestoreInput()
        {
            Settings.FlightStyle = style; Settings.MouseSteering = steering; Settings.MouseAim = aim; Settings.MouseSensitivity = sensitivity;
            InputSystem.RemoveDevice(mouse);
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
        }

        IEnumerator Move(Vector2 delta)
        {
            mouse.MakeCurrent();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(Screen.width, Screen.height) * 0.5f, delta = delta });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(Screen.width, Screen.height) * 0.5f });
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheMouseCarriesTheCrosshairInOriginalFlight()
        {
            FreePlayAt(Db.Stations.First(s => s.system == 19).index);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver && Find<SpaceLevel>().Navigation != null, 60f, "the orbit");
            yield return Run(1f);
            var hud = Find<FlightHud>();
            var ship = Get<ShipController>(hud, "ship");
            var cam = Camera.main;

            yield return Move(new Vector2(1f, 0f));
            yield return WaitFor(() => ship.MouseCrosshairActive, 10f, "the mouse steering");
            ship.CenterMouse();
            yield return null;
            yield return null;
            var crosshair = Get<VisualElement>(hud, "crosshair");
            var panel = crosshair.panel;
            Vector2 At() => Get<Vector2>(hud, "CrosshairPos") + crosshair.parent.worldBound.position;
            var rest = At();
            var centre = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(Screen.width, Screen.height) * 0.5f);
            Assert.Less(Vector2.Distance(rest, centre), 2f, "at rest in the middle of the screen");

            var by = new Vector2(Screen.width * 0.2f, Screen.height * 0.15f);
            var facing = ship.transform.forward;
            yield return Move(by);
            yield return null;
            Assert.Less(Vector2.Distance(by, ship.MouseOffset), 1f, "the offset is the mouse's movement");
            var moved = At() - rest;
            var expected = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(by.x, -by.y)) - RuntimePanelUtils.ScreenToPanel(panel, Vector2.zero);
            Assert.Less(Vector2.Distance(moved, expected), 2f, $"the crosshair moves with the mouse ({moved} for {expected})");
            var lockPoint = cam.WorldToScreenPoint(ship.CrosshairWorldPoint(cam, Vector3.zero));
            Assert.Less(Vector2.Distance((Vector2)lockPoint, cam.pixelRect.center + by), 1f, "the locks' box goes along");
            var dot = Get<VisualElement>(hud, "mouseReticle");
            Assert.AreEqual(DisplayStyle.Flex, dot.resolvedStyle.display, "the dot marks the nose");
            yield return Run(1f);
            Assert.Greater(Vector3.Angle(facing, ship.transform.forward), 3f, "the ship keeps turning");
            Assert.Less(Vector2.Distance(At() - rest, expected), 2f, "the crosshair stays where the mouse left it");

            Settings.FlightStyle = FlightStyles.Free;
            yield return null;
            yield return null;
            Assert.IsFalse(ship.MouseCrosshairActive, "free flight keeps its virtual joystick");
            Settings.FlightStyle = FlightStyles.Original;
            Settings.MouseAim = true;
            yield return null;
            Assert.IsFalse(ship.MouseCrosshairActive, "mouse aim keeps its own reticle");
            Settings.MouseAim = false;
            ship.autopilotTarget = () => ship.transform.position + ship.transform.forward * 5000f;
            yield return null;
            Assert.IsFalse(ship.MouseCrosshairActive, "the autopilot flies the nose");
        }
    }
}
