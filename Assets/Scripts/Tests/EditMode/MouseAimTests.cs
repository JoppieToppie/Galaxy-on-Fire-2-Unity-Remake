using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class MouseAimTests
    {
        [Test]
        public void MouseAimAxisSettlesWithoutOvershoot()
        {
            float error = 20f, rate = 0f;
            for (int i = 0; i < 240; i++)
            {
                float input = ViewAim.Axis(error, 0.12f, 0.0005f);
                rate = Mathf.MoveTowards(rate, input * 0.12f, 0.12f / 400f * 16f);
                error -= rate * 16f;
                Assert.GreaterOrEqual(error, -0.01f, "mouse aim must not overshoot");
            }
            Assert.Less(Mathf.Abs(error), 0.1f);
        }

        [Test]
        public void TheGunsFollowTheAimToTheEdgeOfTheirReach()
        {
            float reach = Settings.MouseGunReachDegrees;
            Assert.AreEqual(22.5f, reach, "EVERSPACE 2's MinMaxYawAngle / MinMaxPitchAngle");
            // A rolled, turned ship: the reach is measured in its own frame.
            var ship = Quaternion.Euler(20f, 130f, 65f);
            Vector3 Aim(float yaw, float pitch) => ship * Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
            void Fires(float yaw, float pitch, float atYaw, float atPitch)
            {
                var gun = ViewAim.GunRotation(ship, Aim(yaw, pitch), reach) * Vector3.forward;
                Assert.Less(Vector3.Angle(gun, Aim(atYaw, atPitch)), 0.05f, $"aim {yaw} / {pitch}");
            }
            Fires(0f, 0f, 0f, 0f);
            Fires(5f, -3f, 5f, -3f);      // past the old 4 degree cone
            Fires(-20f, 20f, -20f, 20f);  // each axis has its own reach
            Fires(40f, 10f, 22.5f, 10f);  // past it: along its edge, not straight ahead
            Fires(-10f, -60f, -10f, -22.5f);
            Assert.AreEqual(ship, ViewAim.GunRotation(ship, Vector3.zero, reach), "no aim: the nose");
        }

        [Test]
        public void MouseControlIsTheTwoSettings()
        {
            var old = new DataUiTestKit.PrefsSnapshot();
            try
            {
                Settings.MouseSteering = true; Settings.MouseAim = false;
                Assert.AreEqual(1, Settings.MouseControl, "steer");
                Settings.MouseControl = 2;
                Assert.IsTrue(Settings.MouseSteering && Settings.MouseAim, "aim");
                Settings.MouseControl = 0;
                Assert.IsFalse(Settings.MouseSteering, "off");
                Assert.AreEqual(0, Settings.MouseControl);
                Settings.MouseSteering = true;   // M
                Assert.AreEqual(2, Settings.MouseControl, "back to the mode used last");
                Settings.MouseControl = 1;
                Assert.IsFalse(Settings.MouseAim, "steer again");
            }
            finally { old.Dispose(); }
        }

        [Test]
        public void ViewAimMigrationUsesOriginalAndMouseAim()
        {
            var old = new DataUiTestKit.PrefsSnapshot();
            try
            {
                Settings.FlightStyle = FlightStyles.ViewAim;
                Settings.MouseAim = false;
                Settings.MigrateViewAimSetting();
                Assert.AreEqual(FlightStyles.Original, Settings.FlightStyle);
                Assert.IsTrue(Settings.MouseAim);
            }
            finally { old.Dispose(); }
        }
    }
}
