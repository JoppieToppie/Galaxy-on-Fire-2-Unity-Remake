using NUnit.Framework;
using UnityEngine;
using GoF2Remake.Vr;

namespace GoF2Remake.Tests
{
    public sealed class VrEyeGazeTests
    {
        [Test]
        public void FixationsAreSmoothed()
        {
            var filter = new VrEyeGaze.EyeGazeFilter();
            filter.Update(new Pose(Vector3.zero, Quaternion.identity), true, 1f / 90f);
            var result = filter.Update(new Pose(Vector3.zero, Quaternion.Euler(2f, 0f, 0f)), true, 1f / 90f);
            Assert.That(Quaternion.Angle(result.pose.rotation, Quaternion.Euler(2f, 0f, 0f)), Is.GreaterThan(0.1f));
            Assert.That(Quaternion.Angle(result.pose.rotation, Quaternion.identity), Is.GreaterThan(0.1f));
        }

        [Test]
        public void SaccadesSnapImmediately()
        {
            var filter = new VrEyeGaze.EyeGazeFilter();
            filter.Update(new Pose(Vector3.zero, Quaternion.identity), true, 1f / 90f);
            var result = filter.Update(new Pose(Vector3.zero, Quaternion.Euler(20f, 0f, 0f)), true, 1f / 90f);
            Assert.That(Quaternion.Angle(result.pose.rotation, Quaternion.Euler(20f, 0f, 0f)), Is.LessThan(0.001f));
        }

        [Test]
        public void TrackingLossHoldsForBlinkThenStops()
        {
            var filter = new VrEyeGaze.EyeGazeFilter();
            filter.Update(new Pose(Vector3.zero, Quaternion.identity), true, 1f / 90f);
            for (int i = 0; i < VrEyeGaze.BlinkHoldFrames; i++) Assert.IsTrue(filter.Update(default, false, 1f / 90f).tracked);
            Assert.IsFalse(filter.Update(default, false, 1f / 90f).tracked);
        }
    }
}
