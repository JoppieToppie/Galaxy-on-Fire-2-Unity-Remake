using NUnit.Framework;
using UnityEngine;
using GoF2Remake.Flight;

namespace GoF2Remake.Tests
{
    public sealed class RocketTrailTests
    {
        [Test]
        public void MissileRibbonHasAWidthWhenItFacesTheCamera()
        {
            var side = RocketTrail.RibbonSide(Vector3.forward, Vector3.forward, Vector3.right);
            Assert.That(side.magnitude, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(Vector3.Dot(side, Vector3.right), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(RocketTrail.SectionDistance, Is.GreaterThan(0f));
        }
    }
}
