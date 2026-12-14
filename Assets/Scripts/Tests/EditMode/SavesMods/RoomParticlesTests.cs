// RoomParticlesTests.cs
// Feature: docs/notes/mods-world.md "Custom hangars and bars" > "particles" (ModInteriors, ForkParticles): Fork Particle Studio
// emitters at points of a mod's room (the GoF3 Manticore hangar's welding sparks).
// Expected values: Fork's cone birth (_frkParticleBirthCone: (cos a x r, 10, sin a x r) normalised, r up to the spread, so a
// spread of 0 throws straight along the axis) and default physics (_frkParticleDefaultPhysics: v += g dt, p += v dt).

using GoF2Remake.Data;
using GoF2Remake.Modding;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class RoomParticlesTests : SavesModsTest
    {
        [Test]
        public void ARoomListsItsParticles()
        {
            WriteMod("d", "t_sparks", "1.0", "", ("interiors.json",
                "[ { 'id': 'h', 'type': 'hangar', 'model': 'h.glb', 'particles': [ " +
                "  { 'at': [1, 2, 3], 'emitters': [ { 'texture': 'particles/spark.png', 'life': [0, 1], 'speed': [2, 4], " +
                "      'gravity': -9, 'spread': 2.5, 'axis': [0, 0, 1], 'burstEvery': [3, 6], 'burstCount': [10, 20], 'sizeStart': [0.1, 0.2] }, " +
                "    { 'life': [1, 1] } ] } ] } ]"));
            ScanAndEnable("t_sparks");
            var d = ModInteriors.Find("t_sparks:h", true);
            Assert.IsNotNull(d, AllMessages(Installed("t_sparks")));
            Assert.AreEqual(1, d.particles.Count);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), d.particles[0].at);
            Assert.AreEqual(1, d.particles[0].emitters.Count, "the emitter without a texture is left out");
            var em = d.particles[0].emitters[0];
            Assert.AreEqual(-9f, em.gravity);
            Assert.AreEqual(2.5f, em.spread);
            CollectionAssert.AreEqual(new[] { 2f, 4f }, em.speed);
            CollectionAssert.AreEqual(new[] { 0f, 0f, 1f }, em.axis);
            CollectionAssert.AreEqual(new[] { 3f, 6f }, em.burstEvery);
            CollectionAssert.AreEqual(new[] { 10, 20 }, em.burstCount);
            StringAssert.Contains("needs a \"texture\"", AllMessages(Installed("t_sparks")));
        }

        [Test]
        public void ABadParticlesEntryIsAWarning()
        {
            WriteMod("d", "t_sparksbad", "1.0", "", ("interiors.json",
                "[ { 'id': 'h', 'type': 'hangar', 'model': 'h.glb', 'particles': [ { 'at': [1, 2] } ] } ]"));
            ScanAndEnable("t_sparksbad");
            ModInteriors.All();
            StringAssert.Contains("a \"particles\" entry is", string.Join("|", Installed("t_sparksbad").Warnings));
        }

        [Test]
        public void SparksBurstAlongTheAxisAndFall()
        {
            var go = new GameObject("sparks");
            try
            {
                var f = go.AddComponent<ForkParticles>();
                f.Init(new CustomForkEmitter
                {
                    texture = "spark.png", life = new[] { 10f, 10f }, speed = new[] { 10f, 10f }, spread = 0f, gravity = -20f,
                    axis = new[] { 1f, 0f, 0f }, burstEvery = new[] { 0.5f, 0.5f }, burstCount = new[] { 5, 5 }, max = 100, rate = 30f,
                });
                f.Step(0.25f);
                Assert.AreEqual(0, f.Count, "a burst-only emitter waits for its burst (the rate is ignored)");
                f.Step(0.3f);
                Assert.AreEqual(5, f.Count, "one burst");
                var (_, v0) = f.ParticleAt(0);
                Assert.AreEqual(10f, v0.x, 1e-4f, "thrown along the axis at the speed");
                Assert.AreEqual(0f, v0.y, 1e-4f);
                f.Step(0.1f);
                var (p, v) = f.ParticleAt(0);
                Assert.AreEqual(-2f, v.y, 1e-4f, "gravity: -20 x 0.1 s");
                Assert.AreEqual(-0.2f, p.y, 1e-4f, "then the velocity moves it");
                Assert.AreEqual(1f, p.x, 1e-4f);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
