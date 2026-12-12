// HyperJumpHandOverTests.cs
// Feature: the seamless planet jump's hand-over (HyperJump.PreparePlanets, docs/notes/navigation.md "Seamless planet travel"):
// the next orbit's own planet takes the place of the planet flown at with nothing on the screen changing. The two orbits'
// backdrops are built from the real tables; the next one turned onto the planet as this one draws it must draw its own planet
// in the same direction, with the same turn, size, mirroring and ring, and the arrival heading carried over the swap must
// face it.

using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class HyperJumpHandOverTests : SandboxTest
    {
        const float M = 0.05f;
        Camera cam;

        [SetUp]
        public void MakeCamera()
        {
            // (Backdrop.Make sets its painter's order through renderer.material, which logs an error out of Play mode)
            LogAssert.ignoreFailingMessages = true;
            cam = new GameObject("HandOver camera").AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        [TearDown]
        public void DropAll()
        {
            foreach (var b in Object.FindObjectsByType<Backdrop>(FindObjectsInactive.Include)) Object.DestroyImmediate(b.gameObject);
            if (cam != null) Object.DestroyImmediate(cam.gameObject);
        }

        static void Place(Backdrop b) => typeof(Backdrop).GetMethod("LateUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(b, null);

        /// <summary>Flies from 'from' at 'to''s planet: both backdrops placed at the hand-over, the next turned onto the first.</summary>
        void HandOver(Database db, int from, int to, out Transform target, out Transform own, out Backdrop left, out Backdrop next, out Quaternion facing)
        {
            LogAssert.ignoreFailingMessages = true;   // (see MakeCamera)
            var here = OrbitLayout.Build(db, from);
            var there = OrbitLayout.Build(db, to);
            left = OrbitBuilder.SpawnBackdrop(here, cam);
            next = OrbitBuilder.SpawnBackdrop(there, cam);
            target = left.PlanetTargets.First(p => p.station == to && !p.orbitPlanet).transform;
            own = next.PlanetTargets.First(p => p.orbitPlanet).transform;
            Assert.IsTrue(left.PlanetLook(target, out var dir, out var rot, out float drawn, out bool mirror, out var tint));
            there.PlanetArrivalPose(from, out var arrivalAt, out var arrivalFacing);
            var g = there.Unplace(new Vector3(arrivalAt.x, arrivalAt.y, -arrivalAt.z) / M);
            next.orbitZ = -g.z * M;
            next.AddOrbitPlanetRing();
            Assert.IsTrue(next.OrbitPlanetPose(out var ownDir, out var ownRot));
            Assert.Less(Vector3.Angle(arrivalFacing * Vector3.forward, ownDir), 0.5f, "the arrival faces the orbit's own planet");
            Assert.IsTrue(next.OrbitPlanetOwnLook(out bool ownMirror, out _));
            var back = HyperJump.HandOverTurn(rot, mirror, ownDir, ownRot, ownMirror);
            next.planetSize = drawn / next.OrbitPlanetBase();
            next.Turn(back, left.SunDirection, 0f);
            next.OrbitPlanetLook(null, tint);
            Place(left);
            Place(next);
            // the ship lined up on the planet; the heading carried over the swap
            var ship = Quaternion.LookRotation(dir, Random.onUnitSphere);
            facing = Quaternion.Inverse(back) * ship;
        }

        /// <summary>The png's lit rim as drawn: its quad's right, or its left mirrored (Backdrop.Build).</summary>
        static Vector3 LitSide(Quaternion rot, bool mirror) => rot * (mirror ? Vector3.left : Vector3.right);

        /// <summary>Drawn alike: the same place, size and lit side; the same turn of its quad when both orbits mirror it alike,
        /// half round (its own mirroring, the next orbit turned so) when not.</summary>
        /// <remarks>'placeDeg': how far apart they may be drawn (a rebuilt sphere half round: its disc's centre, off the png's
        /// middle, flips with it, ~0.08 deg; the stand-in drawn over it shows the planet where it was).</remarks>
        static void AssertSameLook(Backdrop left, Transform target, Backdrop next, Transform own, float placeDeg = 0.05f)
        {
            Assert.IsTrue(left.PlanetLook(target, out var d1, out var r1, out float s1, out bool m1, out _));
            Assert.IsTrue(next.PlanetLook(own, out var d2, out var r2, out float s2, out bool m2, out _));
            Assert.IsTrue(next.OrbitPlanetOwnLook(out bool ownMirror, out _));
            Assert.AreEqual(ownMirror, m2, "the planet its own (no other orbit's mirroring)");
            Assert.Less(Vector3.Angle(d1, d2), 0.01f, "the same direction");
            Assert.Less(Vector3.Angle(LitSide(r1, m1), LitSide(r2, m2)), 0.05f, "lit on the same side");
            if (m1 == m2) Assert.Less(Quaternion.Angle(r1, r2), 0.05f, "the same turn of its quad");
            Assert.AreEqual(s1, s2, s1 * 1e-4f, "the same size");
            // and placed alike (where LateUpdate drew them: position, turn and scale of the quads / rebuilt spheres)
            Assert.Less(Vector3.Angle(target.position, own.position), placeDeg, "drawn in the same place (seen from the camera)");
            Assert.Less(Vector3.Angle(LitSide(target.rotation, m1), LitSide(own.rotation, m2)), 0.05f);
            Assert.AreEqual(target.lossyScale.x, own.lossyScale.x, target.lossyScale.x * 0.02f, "drawn as big");
        }

        [Test]
        public void TheNextOrbitsPlanetTakesThePlaceOfThePlanetFlownAtExactly()
        {
            var db = Database.Load();
            int checkedPairs = 0;
            foreach (var sys in db.Systems)
            {
                if (sys.stations == null || sys.stations.Count < 2) continue;
                int from = sys.stations[0], to = sys.stations[1];
                if (SkyLayers.InPlanetRingOrbit(to)) continue;   // (the ring orbits: their own test)
                HandOver(db, from, to, out var target, out var own, out var left, out var next, out var facing);
                AssertSameLook(left, target, next, own);
                Assert.IsTrue(next.OrbitPlanetPose(out var ownDir, out _));
                Assert.Less(Vector3.Angle(facing * Vector3.forward, ownDir), 0.01f, "the arrival heading faces the planet");
                DropAll();
                MakeCamera();
                if (++checkedPairs >= 6) break;
            }
            Assert.Greater(checkedPairs, 2);
        }

        static float MirrorDrawn(Transform t)
        {
            var block = new MaterialPropertyBlock();
            t.GetComponent<Renderer>().GetPropertyBlock(block);
            return block.GetFloat("_Mirror");
        }

        // The user (2026-12-13, screenshots): some planets' lit side changed on the way in. The orbit left draws the planet flown
        // at mirrored one way, the orbit flown to (its sun on the other side) the other. The next orbit is laid on half round
        // the way to the planet then: its own planet, its own mirroring, lit on the side it was seen lit, and the ship arrives
        // rolled to suit (the arrival heading carries the turn).
        // (with Options > Graphics "3D planets" too: the rebuilt spheres, their companions mirrored with them)
        [TestCase(false)]
        [TestCase(true)]
        public void APlanetLitFromTheOtherSideIsTurnedSoItsLitSideStays(bool rebuiltPlanets)
        {
            bool before = Settings.RebuiltPlanets;
            Settings.RebuiltPlanets = rebuiltPlanets;
            try { LitFromTheOtherSide(rebuiltPlanets); }
            finally { Settings.RebuiltPlanets = before; }
        }

        void LitFromTheOtherSide(bool rebuiltPlanets)
        {
            LogAssert.ignoreFailingMessages = true;   // (see MakeCamera)
            var db = Database.Load();
            int tried = 0;
            foreach (var sys in db.Systems)
            {
                if (sys.stations == null || sys.stations.Count < 2) continue;
                foreach (int from in sys.stations)
                foreach (int to in sys.stations)
                {
                    if (from == to || SkyLayers.InPlanetRingOrbit(to)) continue;
                    if (++tried > 60) Assert.Fail("no planet drawn mirrored the other way by the orbit flown to");
                    HandOver(db, from, to, out var target, out var own, out var left, out var next, out var facing);
                    Assert.IsTrue(left.PlanetLook(target, out _, out _, out _, out bool heldMirror, out var heldTint));
                    if (rebuiltPlanets && target.GetComponentsInChildren<Renderer>().All(r => !r.sharedMaterial.shader.name.Contains("Rebuilt"))) { DropAll(); MakeCamera(); continue; }
                    Assert.IsTrue(next.OrbitPlanetOwnLook(out bool ownMirror, out _));
                    if (heldMirror == ownMirror) { DropAll(); MakeCamera(); continue; }
                    AssertSameLook(left, target, next, own, rebuiltPlanets ? 0.2f : 0.05f);
                    Assert.AreEqual(ownMirror ? 1f : 0f, MirrorDrawn(own), 1e-4f, "its own png mirroring");
                    Assert.IsTrue(next.OrbitPlanetPose(out var ownDir, out _));
                    Assert.Less(Vector3.Angle(facing * Vector3.forward, ownDir), 0.01f, "the arrival heading faces the planet");
                    // The user (2026-12-13): it turned upside down at once there. The planet as the orbit left drew it stands in over
                    // it (to fade under the warp): drawn exactly as there, the same place, turn, size and mirroring.
                    Assert.IsTrue(next.AddOrbitPlanetStandIn(heldMirror, heldTint));
                    Place(next);
                    var standIn = next.OrbitPlanetStandIn;
                    Assert.IsNotNull(standIn);
                    Assert.Less(Vector3.Angle(target.position, standIn.position), 0.05f, "the stand-in where the planet flown at was drawn");
                    Assert.Less(Quaternion.Angle(target.rotation, standIn.rotation), 0.05f, "turned as it was drawn");
                    Assert.AreEqual(target.lossyScale.x, standIn.lossyScale.x, target.lossyScale.x * 0.02f, "as big");
                    Assert.AreEqual(heldMirror ? 1f : 0f, MirrorDrawn(standIn), 1e-4f, "mirrored as it was drawn");
                    Assert.Greater(standIn.GetComponent<Renderer>().sortingOrder, own.GetComponent<Renderer>().sortingOrder, "drawn over the planet");
                    next.DropOrbitPlanetStandIn();
                    Assert.IsNull(next.OrbitPlanetStandIn);
                    return;
                }
            }
            Assert.Fail("no pair of orbits found");
        }

        [Test]
        public void ARingPlanetsRingComesAlongAsBig()
        {
            var db = Database.Load();
            var ringStation = db.Stations.First(s => SkyLayers.InPlanetRingOrbit(s.index));
            int from = db.Systems.First(s => s.index == ringStation.system).stations.First(s => s != ringStation.index);
            HandOver(db, from, ringStation.index, out var target, out var own, out var left, out var next, out _);
            AssertSameLook(left, target, next, own);
            var ringHere = left.GetComponentsInChildren<MeshRenderer>().First(r => r.name.EndsWith("_ring")).transform;
            var ringThere = next.GetComponentsInChildren<MeshRenderer>().First(r => r.name.EndsWith("_ring")).transform;
            Assert.Less((ringHere.position - ringThere.position).magnitude, 0.05f);
            // facing the same way; turned along with its planet (half round where the two orbits mirror it the other way,
            // AssertSameLook: the lit side kept)
            Assert.Less(Vector3.Angle(ringHere.forward, ringThere.forward), 0.05f);
            Assert.Less(Vector3.Angle(ringThere.right, own.right), 0.05f, "turned with its planet");
            Assert.AreEqual(ringHere.lossyScale.x, ringThere.lossyScale.x, ringHere.lossyScale.x * 1e-3f, "the ring as big");
        }
    }
}
