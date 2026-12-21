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
        public void GunAimConvergesOnlyInsideTheCone()
        {
            Assert.AreEqual(Quaternion.identity, AimConvergence.Rotation(Vector3.forward, Vector3.forward, Settings.MouseAimGunConeDegrees));
            Assert.AreEqual(Quaternion.identity, AimConvergence.Rotation(Vector3.forward, Quaternion.AngleAxis(5f, Vector3.up) * Vector3.forward, Settings.MouseAimGunConeDegrees));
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

    internal static class AimConvergence
    {
        public static Quaternion Rotation(Vector3 nose, Vector3 aim, float cone)
            => Vector3.Angle(nose, aim) <= cone ? Quaternion.LookRotation(aim, Vector3.up) : Quaternion.identity;
    }
}
