// ViewAimTests.cs
// The view-aim flight style (FlightStyles.ViewAim, Flight.ViewAim): the stick it asks for, the aim's clamp, and the
// original's flight model (FlightModel.Step) turning the nose onto a fixed aim without hunting past it.

using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ViewAimTests
    {
        static FlightModel Model(float handling)
        {
            var m = new FlightModel { TrackAnalogInput = true, Sensitivity = 2.7f };   // ShipController under mouse steering
            m.Configure(new FlightStats { handling = handling });
            return m;
        }

        [Test]
        public void TheStickTurnsTowardTheAim()
        {
            Assert.Greater(ViewAim.Axis(10f, 0.05f, 0.0003f), 0f);
            Assert.Less(ViewAim.Axis(-10f, 0.05f, 0.0003f), 0f);
            Assert.AreEqual(1f, ViewAim.Axis(40f, 0.05f, 0.0003f), 1e-5f, "far off: full stick");
            Assert.AreEqual(0f, ViewAim.Axis(0.01f, 0.05f, 0.0003f), "on the aim: let go");
            Assert.Less(ViewAim.Axis(0.5f, 0.05f, 0.0003f), ViewAim.Axis(2f, 0.05f, 0.0003f), "closer in: less stick");
        }

        [Test]
        public void TheOffsetIsRightAndUpOfTheNose()
        {
            var off = ViewAim.Offset(Quaternion.identity, Quaternion.Euler(-10f, 20f, 0f) * Vector3.forward);
            Assert.AreEqual(20f, off.x, 0.5f);
            Assert.AreEqual(10f, off.y, 0.5f);
            // The ship's own frame: rolled 90 deg right, a point above the world's horizon is to the ship's left.
            var rolled = Quaternion.Euler(0f, 0f, -90f);
            var up = ViewAim.Offset(rolled, Quaternion.Euler(-10f, 0f, 0f) * Vector3.forward);
            Assert.AreEqual(-10f, up.x, 0.5f);
            Assert.AreEqual(0f, up.y, 0.5f);
        }

        [Test]
        public void TheAimStaysWithinItsReach()
        {
            var aim = ViewAim.Move(Vector3.forward, new Vector2(5000f, 0f), 0.05f, Vector3.up, Vector3.right, Vector3.forward, 25f);
            Assert.AreEqual(25f, Vector3.Angle(Vector3.forward, aim), 0.01f);
            Assert.Greater(aim.x, 0f, "the mouse moved right: the aim is right");
            var upAim = ViewAim.Move(Vector3.forward, new Vector2(0f, 100f), 0.05f, Vector3.up, Vector3.right, Vector3.forward, 25f);
            Assert.Greater(upAim.y, 0f, "the mouse moved up: the aim is up");
            Assert.AreEqual(5f, Vector3.Angle(Vector3.forward, upAim), 0.01f);
        }

        [Test]
        public void TheAimHasNoLimit()
        {
            // ShipController passes maxDeg 180: the aim can go anywhere round the ship (off screen the HUD pins it to the edge).
            var aim = Vector3.forward;
            for (int i = 0; i < 4; i++) aim = ViewAim.Move(aim, new Vector2(800f, 0f), 0.05f, Vector3.up, Vector3.right, Vector3.forward, 180f);
            Assert.AreEqual(160f, Vector3.Angle(Vector3.forward, aim), 0.1f, "four 40 deg moves: 160 deg round, past the side");
            var flick = ViewAim.Move(Vector3.forward, new Vector2(100000f, 0f), 0.05f, Vector3.up, Vector3.right, Vector3.forward, 180f);
            Assert.AreEqual(ViewAim.MaxFlickDeg, Vector3.Angle(Vector3.forward, flick), 0.1f, "one huge flick: no wrap past 180");
            Assert.Greater(flick.x, 0f);
        }

        [Test]
        public void TheNoseTurnsRoundToAnAimBehind()
        {
            var m = Model(120f);
            var rot = Quaternion.identity;
            var aim = (Quaternion.Euler(-20f, 150f, 0f) * Vector3.forward).normalized;
            for (int i = 0; i < 60 * 8; i++)
            {
                var off = ViewAim.Offset(rot, aim);
                var stick = new Vector2(ViewAim.Axis(off.x, m.TopTurnDegPerMs(false), m.TurnRampDegPerMs2(false)),
                                        ViewAim.Axis(off.y, m.TopTurnDegPerMs(true), m.TurnRampDegPerMs2(true)));
                var r = m.Step(-stick, 1000f / 60f, rot * Vector3.up, rot * Vector3.right);
                rot = rot * Quaternion.Euler(r.pitchDeg, -r.yawDeg, r.rollDeg);
            }
            Assert.Less(Vector3.Angle(rot * Vector3.forward, aim), 0.5f);
        }

        [TestCase(60f)]
        [TestCase(120f)]
        [TestCase(250f)]
        public void TheNoseSettlesOnTheAimWithoutHunting(float handling)
        {
            var m = Model(handling);
            var rot = Quaternion.identity;
            var aim = (Quaternion.Euler(-12f, 25f, 0f) * Vector3.forward).normalized;
            float dt = 1000f / 60f, worstAfterReach = 0f;
            bool reached = false;
            for (int i = 0; i < 60 * 6; i++)
            {
                var off = ViewAim.Offset(rot, aim);
                var stick = new Vector2(ViewAim.Axis(off.x, m.TopTurnDegPerMs(false), m.TurnRampDegPerMs2(false)),
                                        ViewAim.Axis(off.y, m.TopTurnDegPerMs(true), m.TurnRampDegPerMs2(true)));
                var r = m.Step(-stick, dt, rot * Vector3.up, rot * Vector3.right);
                rot = rot * Quaternion.Euler(r.pitchDeg, -r.yawDeg, r.rollDeg);   // ShipController: transform.Rotate(.., Space.Self)
                float err = Vector3.Angle(rot * Vector3.forward, aim);
                if (err < 1f) reached = true;
                else if (reached) worstAfterReach = Mathf.Max(worstAfterReach, err);
            }
            Assert.IsTrue(reached, "the nose came onto the aim");
            Assert.Less(Vector3.Angle(rot * Vector3.forward, aim), 0.5f, "and stays there");
            Assert.Less(worstAfterReach, 2f, "no swing back out past the circle");
        }

        [Test]
        public void TheStyleIsNamedAndFliesTheOriginal()
        {
            Assert.AreEqual(4, FlightStyles.Count);
            Assert.IsFalse(FlightStyles.IsFree(FlightStyles.ViewAim));
            Assert.AreEqual(FlightStyles.ViewAim, SessionRules.ParseFlight("viewaim"));
            Assert.AreEqual("viewaim", SessionRules.FlightText(FlightStyles.ViewAim));
            Assert.IsTrue(Modding.ModFlight.TryParseStyle("viewaim", out int s));
            Assert.AreEqual(FlightStyles.ViewAim, s);
        }
    }
}
