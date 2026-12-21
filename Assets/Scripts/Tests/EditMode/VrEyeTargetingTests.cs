using NUnit.Framework;
using UnityEngine;
using GoF2Remake.Vr;

namespace GoF2Remake.Tests
{
    public sealed class VrEyeTargetingTests
    {
        [Test]
        public void PicksNearestTargetInsideConeAndRejectsOutside()
        {
            var points = new[] { new Vector3(0f, 0f, 20f), new Vector3(0.2f, 0f, 5f), new Vector3(5f, 0f, 5f) };
            Assert.AreEqual(1, VrEyeTargeting.PickNearestInCone(Vector3.zero, Vector3.forward, points, 4f));
        }
    }
}
