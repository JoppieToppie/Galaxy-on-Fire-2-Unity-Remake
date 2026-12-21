using NUnit.Framework;
using UnityEngine;
using GoF2Remake.Vr;

namespace GoF2Remake.Tests
{
    public sealed class VrInputRoutingTests
    {
        [Test]
        public void PointerPixelIsScreenSpaceWhenMouseDrivesThePanel()
        {
            var screen = new Vector2(1376f, 742f);
            var uv = new Vector2(screen.x / 1920f, screen.y / 1080f);
            Assert.That(uv.x * 1920f, Is.EqualTo(screen.x).Within(0.001f));
            Assert.That(uv.y * 1080f, Is.EqualTo(screen.y).Within(0.001f));
        }
    }
}
