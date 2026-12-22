using NUnit.Framework;
using UnityEngine;
using GoF2Remake.Vr;

namespace GoF2Remake.Tests
{
    public sealed class VrAimReticleTests
    {
        [Test]
        public void AimPointFollowsShipForwardNotHead()
        {
            var point = VrAimReticle.ShipForwardPoint(new Vector3(3f, 4f, 5f), Quaternion.Euler(0f, 90f, 0f), 25f);
            Assert.That(Vector3.Distance(point, new Vector3(28f, 4f, 5f)), Is.LessThan(0.001f));
        }
    }
}
