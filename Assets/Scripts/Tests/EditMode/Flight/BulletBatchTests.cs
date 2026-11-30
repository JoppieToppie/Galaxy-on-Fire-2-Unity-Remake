// BulletBatchTests.cs
// Feature: weapons.md "Batched bullets" (Flight.BulletBatch). Expected behaviour: the batch's Burst job picks every asteroid
// a shot's path enters (Gun.Enters, FirstAsteroid's test), in the list's order, and nothing far off the path; and guns run
// through the batch (their hit tests queued, the hull sweeps answered by SpherecastCommand, the rocks by the job) hit the
// same targets, at the same points, in the same order as the per-gun path (Gun.Update).

using System.Collections.Generic;
using System.Globalization;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class BulletBatchTests : SandboxTest
    {
        readonly List<GameObject> made = new List<GameObject>();
        readonly List<Target> added = new List<Target>();
        System.IDisposable collision;

        [SetUp]
        public void ExactHulls()
        {
            collision = new SettingsScope<int>(() => Settings.ShipCollision, v => Settings.ShipCollision = v);
            Settings.ShipCollision = SessionRules.CollisionExact;
        }

        [TearDown]
        public void CleanUp()
        {
            BulletBatch.TestDefer = false;
            BulletBatch.JobFrom = BulletBatch.From;
            BulletBatch.DisposeNative();
            collision?.Dispose();
            foreach (var t in added) Target.All.Remove(t);
            added.Clear();
            foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
            made.Clear();
        }

        [Test]
        public void TheRockJobPicksEveryAsteroidAPathEnters()
        {
            var rng = new System.Random(11);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            int entered = 0, overflowed = 0, paths = 0;
            foreach (float far in new[] { 0f, 40000f })   // near the origin and far out (float error grows)
            {
                var origin = new Vector3(far, -0.5f * far, 0.25f * far);
                var spheres = new Vector4[150];
                for (int k = 0; k < spheres.Length; k++)
                    spheres[k] = new Vector4(origin.x + R(-900, 900), origin.y + R(-400, 400), origin.z + R(-900, 900), R(3f, 90f));
                const int n = 4000;
                var from = new Vector3[n];
                var to = new Vector3[n];
                for (int s = 0; s < n; s++)
                {
                    // Most paths start near a rock (inside, on its skin or beside it); a few have no length.
                    var c = spheres[rng.Next(spheres.Length)];
                    float r = c.w * R(0f, 1.6f);
                    from[s] = new Vector3(c.x, c.y, c.z) + Random3(rng) * r;
                    to[s] = s % 50 == 0 ? from[s] : from[s] + Random3(rng) * R(0.5f, 80f);
                }
                var picks = BulletBatch.PickRocks(from, to, spheres, out var counts, out int slots);
                for (int s = 0; s < n; s++, paths++)
                {
                    var d = to[s] - from[s];
                    float len = d.magnitude;
                    var expected = new List<int>();
                    if (len >= 1e-5f)
                        for (int k = 0; k < spheres.Length; k++)
                            if (Gun.Enters(new Vector3(spheres[k].x, spheres[k].y, spheres[k].z), spheres[k].w, from[s], d / len, len, out _)) expected.Add(k);
                    entered += expected.Count;
                    if (counts[s] > slots)
                    {
                        overflowed++;
                        Assert.GreaterOrEqual(counts[s], expected.Count, "too many to list, but no fewer than it enters");
                        continue;
                    }
                    var got = new List<int>();
                    for (int k = 0; k < counts[s]; k++) got.Add(picks[s * slots + k]);
                    for (int k = 1; k < got.Count; k++) Assert.Less(got[k - 1], got[k], "in the list's order");
                    foreach (int k in expected) CollectionAssert.Contains(got, k, $"path {s} enters rock {k}");
                    foreach (int k in got)
                    {
                        var c = new Vector3(spheres[k].x, spheres[k].y, spheres[k].z);
                        Assert.LessOrEqual(Gun.DistanceToSegment(c, from[s], to[s]), spheres[k].w * 1.001f + 0.6f, $"path {s}: rock {k} near it");
                    }
                }
            }
            Assert.Greater(entered, 1000, "the paths enter rocks often enough to tell");
            Assert.Less(overflowed, paths / 20, "the slots hold nearly every path's rocks");
        }

        static Vector3 Random3(System.Random rng)
        {
            var v = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.up;
        }

        // ---- the same guns through both paths --------------------------------------------------------------------------

        Target Add(string name, Vector3 at, float radius)
        {
            var go = new GameObject(name);
            made.Add(go);
            go.transform.position = at;
            var t = go.AddComponent<Target>();
            t.radius = radius;
            t.hp = t.maxHp = 100f;
            if (!Target.All.Contains(t)) Target.All.Add(t);   // OnEnable doesn't run in edit mode
            added.Add(t);
            return t;
        }

        /// <summary>A block of 'size' metres with a hull: a ship's (target) or the orbit's scenery (no target).</summary>
        Target Block(string name, Vector3 at, Vector3 size, bool scenery = false)
        {
            var root = new GameObject(name);
            made.Add(root);
            root.transform.position = at;
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            made.Add(c);
            c.transform.SetParent(root.transform, false);
            c.transform.localScale = size;
            if (scenery)
            {
                Assert.IsNotNull(HullCollision.Attach(root, null, null), "the station block is a hull");
                return null;
            }
            var t = root.AddComponent<Target>();
            t.isShip = true;
            t.hp = t.maxHp = 100f;
            if (!Target.All.Contains(t)) Target.All.Add(t);
            added.Add(t);
            Assert.IsNotNull(HullCollision.Attach(root, t, null), "the ship block is a hull");
            return t;
        }

        static string F(Vector3 p) =>
            p.x.ToString("R", CultureInfo.InvariantCulture) + "," + p.y.ToString("R", CultureInfo.InvariantCulture) + "," + p.z.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>The scene's guns fired and flown 'frames' frames, through the batch or not: every hit and stop, in order.</summary>
        List<string> Fly(bool batched, List<Target> ships, List<Target> shipsAndRocks, List<Vector3> aims, Target shooter, int frames, out int answered)
        {
            var log = new List<string>();
            var item = Database.Shared.Item(0);
            var guns = new List<(Gun gun, Vector3 from, Vector3 aim, List<Target> targets)>();
            for (int k = 0; k <= 16; k++)
            {
                bool npc = k < 12 || k == 16;
                var gun = npc ? new Gun(item, 10f, 40f, 4, 3000f, 16f) { owner = shooter } : new Gun(item, Vector3.zero, false) { owner = shooter };
                Assert.IsTrue(gun.Batchable, "a plain gun");
                int g = k;
                gun.Hit += (i, t, p) => log.Add($"gun {g} bullet {i} hit {t.name} at {F(p)}");
                gun.SceneryHit += p => log.Add($"gun {g} stopped at {F(p)}");
                float a = k * Mathf.PI * 2f / 16f;
                var from = new Vector3(Mathf.Cos(a) * 60f, Mathf.Sin(a) * 40f, -20f);
                var aim = aims[k % aims.Count] + new Vector3((k % 3 - 1) * 2.5f, (k % 5 - 2) * 1.5f, 0f);
                // The last one 2 m off hull A's side, firing away from it: its sweeps start touching the hull (distance 0).
                if (k == 16) { from = new Vector3(-30f, 10f, 200f); aim = new Vector3(100f, 10f, 200f); }
                guns.Add((gun, from, aim, npc ? ships : shipsAndRocks));
            }
            answered = 0;
            for (int f = 0; f < frames; f++)
            {
                foreach (var (gun, from, aim, targets) in guns)
                {
                    gun.TryFire(from, Quaternion.LookRotation(aim - from), false);
                    if (batched) BulletBatch.Update(gun, 16f, targets, null, null, null, Vector3.forward);
                    else gun.Update(16f, targets, null);
                }
                if (batched)
                {
                    BulletBatch.Run();
                    answered += BulletBatch.LastPrecomputed;
                }
            }
            return log;
        }

        [Test]
        public void GunsThroughTheBatchHitTheSameAsGunByGun()
        {
            Block("station", new Vector3(0f, 0f, 320f), new Vector3(120f, 80f, 20f), scenery: true);
            var ships = new List<Target>
            {
                Block("hull A", new Vector3(-40f, 10f, 200f), new Vector3(16f, 8f, 30f)),
                Block("hull B", new Vector3(35f, -15f, 230f), new Vector3(16f, 8f, 30f)),
                Block("hull C", new Vector3(0f, 30f, 260f), new Vector3(16f, 8f, 30f)),
                Add("cube A", new Vector3(-20f, -25f, 150f), 7f),
                Add("cube B", new Vector3(25f, 25f, 170f), 7f),
                Add("cube C", new Vector3(60f, 0f, 280f), 7f),
            };
            foreach (var s in ships) s.isShip = true;
            var rocks = new List<Target>();
            var rockAt = new[] { new Vector3(-10f, 0f, 120f), new Vector3(30f, -10f, 100f), new Vector3(-50f, 20f, 140f),
                                 new Vector3(5f, 35f, 180f), new Vector3(45f, 10f, 160f), new Vector3(-30f, -30f, 250f) };
            for (int k = 0; k < rockAt.Length; k++)
            {
                var r = Add("rock " + k, rockAt[k], 6f + 1.5f * k);
                r.isAsteroid = true;
                rocks.Add(r);
            }
            var shooter = Add("shooter", new Vector3(0f, 0f, -40f), 4f);
            Target.All.Remove(shooter);   // (only the guns' owner)
            var shipsAndRocks = new List<Target>(ships);
            shipsAndRocks.AddRange(rocks);
            var aims = new List<Vector3> { new Vector3(0f, 0f, 320f), new Vector3(30f, 20f, 320f) };
            foreach (var t in shipsAndRocks) aims.Add(t.transform.position);
            Physics.SyncTransforms();

            var direct = Fly(false, ships, shipsAndRocks, aims, shooter, 60, out _);
            BulletBatch.TestDefer = true;
            BulletBatch.JobFrom = 0;
            var viaBatch = Fly(true, ships, shipsAndRocks, aims, shooter, 60, out int answered);

            Assert.Greater(answered, 100, "the batch answered the shots with its jobs");
            Assert.Greater(direct.Count, 30, "the guns hit and stop often enough to tell");
            Assert.IsTrue(direct.Exists(l => l.Contains("hit hull")), "hull hits");
            Assert.IsTrue(direct.Exists(l => l.Contains("hit cube")), "cube hits");
            Assert.IsTrue(direct.Exists(l => l.Contains("stopped")), "stops on the station or a rock");
            for (int k = 0; k < Mathf.Min(direct.Count, viaBatch.Count); k++) Assert.AreEqual(direct[k], viaBatch[k], $"event {k}");
            Assert.AreEqual(direct.Count, viaBatch.Count, "as many events");
        }
    }
}
