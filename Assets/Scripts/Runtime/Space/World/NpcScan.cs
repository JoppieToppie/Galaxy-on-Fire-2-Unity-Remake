// NpcScan.cs
// Remake (performance, 2026-11-30): the box tests of the NPC target and wake scans (NpcShipTargeting: a ship without a
// target takes the first enemy in its detection box, SmartPick's candidates, a sleeper's wake-up) for every scanning ship
// of the orbit at once, in a Burst job across the worker threads (multicore phones). N ships x M enemies box tests a frame
// were each an engine call or two on the main thread.
//
// The first ship that scans in a frame builds the batch: the ships that will likely scan (NpcShip.ScanCandidate), each
// one's enemy list as ids into one table of targets (mapped again only when its list changed), the targets' centres
// (Target.BroadSphere, measured once a frame: the same numbers the managed test reads afterwards) and each ship's position
// and reach. The job answers in-box or not per (ship, enemy); the ship's scan then walks its list as before and runs the
// managed checks (Pursuable, cloak, SmartEligible...) only on the enemies in its box. A ship whose position, reach or
// enemy list changed since the batch (a push, a script) tests on the main thread, as does every ship with fewer than
// JobFrom scanning ships in the orbit. Both paths use NpcScanMath.Within, so they can't disagree.

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using GoF2Remake.Flight;
using UnityEngine;

namespace GoF2Remake.World
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    static class NpcScan
    {
        /// <summary>Fewer scanning ships than this test on the main thread (the job's overhead isn't worth it).</summary>
        public const int JobFrom = 8;
        /// <summary>Targets the id table may hold before it starts again (destroyed ones stay in it until then).</summary>
        const int MaxIds = 4096;

        static int frame = -1;
        static Traffic batchTraffic;
        static bool active;
        /// <summary>Goes up with every batch, never back (a ship's slot is this frame's when its stamp is this).</summary>
        internal static int Stamp;
        /// <summary>The id table's generation: a ship's mapped list is valid while its generation is this.</summary>
        internal static int Gen = 1;

        static readonly Dictionary<Target, int> ids = new Dictionary<Target, int>(SameObject.Instance);
        static readonly List<Target> byId = new List<Target>();
        static readonly List<NpcShip> ships = new List<NpcShip>();
        static int[] centreStamp = new int[64];
        static Vector3[] centreOf = new Vector3[64];
        static int[] flatIds = new int[256], starts = new int[16], counts = new int[16];
        static Vector4[] selfReach = new Vector4[16];
        static byte[] hits = new byte[256];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            frame = -1;
            batchTraffic = null;
            active = false;
            ships.Clear();
            ClearIds();
        }

        static void ClearIds()
        {
            ids.Clear();
            byId.Clear();
            Gen++;
        }

        /// <summary>True when this frame has a batch for 'traffic' (made now by the first ship asking).</summary>
        internal static bool Ready(Traffic traffic)
        {
            if ((object)traffic == null) return false;
            int f = Time.frameCount;
            if (f != frame) Build(traffic, f);
            return active && ReferenceEquals(traffic, batchTraffic);
        }

        /// <summary>Slot 'slot' of this frame's batch: its enemy's centre is in its ship's box.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool Hit(int slot) => hits[slot] != 0;

        /// <summary>The target's id in the table (-1 for none), added when new.</summary>
        internal static int IdOf(Target t)
        {
            if ((object)t == null) return -1;
            if (ids.TryGetValue(t, out int id)) return id;
            id = byId.Count;
            byId.Add(t);
            ids.Add(t, id);
            Grow(ref centreOf, id + 1);
            Grow(ref centreStamp, id + 1);
            return id;
        }

        static void Build(Traffic traffic, int f)
        {
            frame = f;
            active = false;
            if (!ReferenceEquals(traffic, batchTraffic) || byId.Count > MaxIds) ClearIds();   // a new level, or many dead kept
            batchTraffic = traffic;
            ships.Clear();
            foreach (var s in traffic.Ships) if (s != null && s.ScanCandidate) ships.Add(s);
            int n = ships.Count;
            if (n < JobFrom) { ships.Clear(); return; }
            Stamp++;
            Grow(ref starts, n);
            Grow(ref counts, n);
            Grow(ref selfReach, n);
            int total = 0;
            for (int j = 0; j < n; j++)
            {
                var s = ships[j];
                var list = s.ScanMap(out int m);
                var self = s.transform.position;
                float reach = s.ScanReachNow;
                s.ScanSlot(Stamp, total, self, reach);
                Grow(ref flatIds, total + m);
                System.Array.Copy(list, 0, flatIds, total, m);
                for (int k = 0; k < m; k++)
                {
                    int id = list[k];
                    if (id < 0 || centreStamp[id] == Stamp) continue;
                    centreStamp[id] = Stamp;
                    byId[id].BroadSphere(f, out centreOf[id]);   // (a destroyed one: its last centre; the scan's Valid drops it)
                }
                starts[j] = total;
                counts[j] = m;
                selfReach[j] = new Vector4(self.x, self.y, self.z, reach);
                total += m;
            }
            ships.Clear();
            Grow(ref hits, total);
            RunKernel(centreOf, byId.Count, flatIds, total, selfReach, starts, counts, n, hits);
            active = true;
        }

        /// <summary>The Burst job over 'shipCount' ships: hits[k] = 1 when target ids[k]'s centre is in the box of the ship
        /// whose range (starts / counts) holds slot k (selfReach: its position and reach), else 0 (an id -1 too).</summary>
        internal static void RunKernel(Vector3[] centres, int centreCount, int[] slotIds, int slots, Vector4[] shipSelfReach,
                                       int[] shipStarts, int[] shipCounts, int shipCount, byte[] result)
        {
            var c = new NativeArray<Vector3>(math.max(1, centreCount), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var id = new NativeArray<int>(math.max(1, slots), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var h = new NativeArray<byte>(math.max(1, slots), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var sr = new NativeArray<Vector4>(math.max(1, shipCount), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var st = new NativeArray<int>(math.max(1, shipCount), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var ct = new NativeArray<int>(math.max(1, shipCount), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            try
            {
                NativeArray<Vector3>.Copy(centres, 0, c, 0, centreCount);
                NativeArray<int>.Copy(slotIds, 0, id, 0, slots);
                NativeArray<Vector4>.Copy(shipSelfReach, 0, sr, 0, shipCount);
                NativeArray<int>.Copy(shipStarts, 0, st, 0, shipCount);
                NativeArray<int>.Copy(shipCounts, 0, ct, 0, shipCount);
                new NpcScanMath.BoxJob { centres = c, ids = id, selfReach = sr, starts = st, counts = ct, hits = h }
                    .Schedule(shipCount, 4).Complete();
                NativeArray<byte>.Copy(h, 0, result, 0, slots);
            }
            finally
            {
                c.Dispose(); id.Dispose(); h.Dispose(); sr.Dispose(); st.Dispose(); ct.Dispose();
            }
        }

        static void Grow<T>(ref T[] a, int n)
        {
            if (a.Length < n) System.Array.Resize(ref a, math.max(n, a.Length * 2));
        }

        /// <summary>Reference identity (Unity's Equals compares a destroyed object with null).</summary>
        sealed class SameObject : IEqualityComparer<Target>
        {
            public static readonly SameObject Instance = new SameObject();
            public bool Equals(Target a, Target b) => ReferenceEquals(a, b);
            public int GetHashCode(Target t) => RuntimeHelpers.GetHashCode(t);
        }
    }

    /// <summary>The box test both the managed scans (NpcShip.Within) and the Burst job use. [BurstCompile]: the patch weaver
    /// leaves the type alone (Burst can't run its managed check).</summary>
    [BurstCompile]
    static class NpcScanMath
    {
        /// <summary>The detection box (PlayerFighter::update): the delta within +-r on every axis.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool Within(float dx, float dy, float dz, float r) => math.abs(dx) < r && math.abs(dy) < r && math.abs(dz) < r;

        [BurstCompile(CompileSynchronously = true)]
        internal struct BoxJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<Vector3> centres;
            [ReadOnly] public NativeArray<int> ids, starts, counts;
            [ReadOnly] public NativeArray<Vector4> selfReach;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<byte> hits;   // each ship writes its own range

            public void Execute(int ship)
            {
                float4 sr = selfReach[ship];
                int start = starts[ship], end = start + counts[ship];
                for (int k = start; k < end; k++)
                {
                    int id = ids[k];
                    if (id < 0) { hits[k] = 0; continue; }
                    float3 c = centres[id];
                    hits[k] = (byte)(Within(c.x - sr.x, c.y - sr.y, c.z - sr.z, sr.w) ? 1 : 0);
                }
            }
        }
    }
}
