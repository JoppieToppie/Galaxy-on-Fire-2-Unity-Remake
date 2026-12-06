// NpcScanJobTests.cs
// Feature: World.NpcScan (the NPC target / wake scans' box tests in a Burst job, NpcShipTargeting.ScanHits): the job's
// answer for every (ship, enemy) slot equals the managed box test the scans run without it (NpcShip.Within, per axis
// |centre - self| < reach), on random snapshots with centres exactly on a box's edge and empty (-1) slots.

using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class NpcScanJobTests
    {
        [Test]
        public void BurstKernelMatchesManagedBoxTest()
        {
            var rng = new System.Random(20261130);
            float R(float span) => (float)(rng.NextDouble() * 2.0 - 1.0) * span;
            int checkedSlots = 0, inBox = 0;
            for (int round = 0; round < 40; round++)
            {
                int targets = rng.Next(1, 120), ships = rng.Next(1, 60);
                var centres = new Vector3[targets];
                for (int t = 0; t < targets; t++) centres[t] = new Vector3(R(5000f), R(5000f), R(5000f));
                var selfReach = new Vector4[ships];
                var starts = new int[ships];
                var counts = new int[ships];
                var ids = new System.Collections.Generic.List<int>();
                for (int s = 0; s < ships; s++)
                {
                    var self = rng.Next(4) == 0 ? centres[rng.Next(targets)] + new Vector3(R(200f), R(200f), R(200f))
                                                : new Vector3(R(5000f), R(5000f), R(5000f));
                    float reach = rng.Next(3) == 0 ? 2500f : (float)rng.NextDouble() * 4000f;
                    // A centre exactly on the box's edge on one axis (the test is strict: not in it).
                    if (rng.Next(3) == 0) reach = Mathf.Abs(centres[rng.Next(targets)].x - self.x);
                    selfReach[s] = new Vector4(self.x, self.y, self.z, reach);
                    starts[s] = ids.Count;
                    counts[s] = rng.Next(0, 80);
                    for (int k = 0; k < counts[s]; k++) ids.Add(rng.Next(10) == 0 ? -1 : rng.Next(targets));
                }
                var slotIds = ids.ToArray();
                var hits = new byte[slotIds.Length];
                for (int k = 0; k < hits.Length; k++) hits[k] = 7;   // every slot must be written
                NpcScan.RunKernel(centres, targets, slotIds, slotIds.Length, selfReach, starts, counts, ships, hits);
                for (int s = 0; s < ships; s++)
                {
                    var sr = selfReach[s];
                    var self = new Vector3(sr.x, sr.y, sr.z);
                    for (int k = starts[s]; k < starts[s] + counts[s]; k++)
                    {
                        int id = slotIds[k];
                        bool expected = id >= 0 && NpcShip.Within(centres[id] - self, sr.w);
                        Assert.That(hits[k], Is.EqualTo(expected ? (byte)1 : (byte)0), $"round {round}, ship {s}, slot {k}");
                        checkedSlots++;
                        if (expected) inBox++;
                    }
                }
            }
            Assert.That(checkedSlots, Is.GreaterThan(1000));
            Assert.That(inBox, Is.GreaterThan(50), "the snapshots should put some enemies in the boxes");
        }

        [Test]
        public void NoShipsRunsNothing()
        {
            var hits = new byte[0];
            NpcScan.RunKernel(new Vector3[0], 0, new int[0], 0, new Vector4[0], new int[0], new int[0], 0, hits);
            Assert.That(hits, Is.Empty);
        }
    }
}
