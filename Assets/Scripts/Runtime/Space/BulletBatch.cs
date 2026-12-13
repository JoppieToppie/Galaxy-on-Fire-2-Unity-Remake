// BulletBatch.cs
// Remake (performance, 2026-11-30): the bullets' hit tests of a busy frame (a fleet battle) in one batch, the physics casts
// and the asteroid tests on the worker threads (multicore phones). Gun.Update resolved each gun at once: per bullet two
// sphere casts (HullCollision.CastScenery, then Cast through ShotSweep's cache) and a walk over every asteroid
// (Gun.FirstAsteroid), all on the main thread.
//
// The callers (NpcShip, WeaponSystem, TurretCore, CapitalShip, NetShotMirror) call Update(gun, ..., rig, ...) where they
// called gun.Update + rig.UpdateVisuals. While the batch is on (the last frame had From live shots or more, Play mode only)
// that takes the gun's turn without resolving it:
//   Tick     the reload and the heat at once (TryFire's Ready reads them later in the caller's Update)
//   Step     a Batchable gun's bullets fly at once (Gun.Step with defer: nothing in their flight reads what another shot's
//            hit changes) and each one's segment is queued (AddShot); any other gun (homing, rockets, bombs, mines, beams)
//            waits whole: its Step runs at its turn in the batch
// Run (a player loop step right after the scripts' Update, or Settle) takes the queue in the callers' order, bullet by
// bullet, with the same code as the per-gun path (Gun.TestShot): the hits, kills, deflections, echoes and events come in
// the order they did, each test seeing what the earlier ones did. With JobFrom shots or more it first answers, for every
// queued segment, the hull sweep (SpherecastCommand.ScheduleBatch, the managed cast's mask, radius and query) and which
// asteroids it may enter (RockJob, Burst, a margin over float error); Gun's TestHits / TestTargets / FirstAsteroid then take
// those answers through CastScenery / Cast / RockPicks for that very segment, and ask the managed way otherwise (a path cut
// short by a hull or rock, a sweep with as many hits as its slots or two at the same distance, more rocks than its slots).
// The rig's visuals of each gun follow its resolve, with the camera and direction of the caller's turn.
//
// What reads a gun's bullets settles first (Settle: Gun.IsActive, TryFire when ready, Inject, ShootDown, RemoveAll,
// BombInFlight, SteerBullet, a beam's Ready, Hit / AreaHit / Ignited handlers added or removed, any direct Gun.Update), so
// it sees them as the per-gun path left them. A bullet cleared from outside before the run (GunRig.HideAll: a ship's death,
// its gun swapped) is still tested, as it was at its gun's update, and cleared again after. What the batch can't keep:
// the tests see the world as it is at the run (the ships moved since their guns' turn), and what reads the targets in
// between (an AI checking Alive) sees the hits a little later in the frame.
// Fewer live shots than From, in edit mode and in the tests: the per-gun path (Gun.Update at once).

using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.LowLevel;

namespace GoF2Remake.Flight
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class BulletBatch
    {
        /// <summary>Live shots a frame from which the next frame is batched (and a run precomputes its casts).</summary>
        public const int From = 64;
        /// <summary>Shots a run needs to precompute (tests: 0).</summary>
        internal static int JobFrom = From;
        /// <summary>Tests: batch in edit mode too (Run by hand).</summary>
        internal static bool TestDefer;
        /// <summary>Tests: the shots the last run answered with the jobs.</summary>
        internal static int LastPrecomputed;

        const int MaxHits = 8, RockSlots = 8;

        struct Entry
        {
            public Gun gun;
            public GunRig rig;
            public Camera cam;
            public Vector3 forward;
            public float dtMs;
            public IReadOnlyList<Target> targets;
            public Target lockTarget;
            public bool whole;              // not Batchable: its whole Step waits
            public int shot0, shotEnd, watch0, watchEnd;
        }

        /// <summary>A queued bullet: a shot's hit test (shots), or a live bullet of a whole gun (watched).</summary>
        struct Shot
        {
            public Gun gun;
            public int index;
            public uint generation;
            public float timer;             // as the gun's turn left it
            public Vector3 from, to;        // this frame's path (shots)
            public bool fresh, cleared;     // cleared: from outside before the run
            public int hits;                // the sweep's usable hits, -1 = ask the managed cast
        }

        static Entry[] entries = new Entry[64];
        static Shot[] shots = new Shot[256], watched = new Shot[32];
        static int entryCount, shotCount, watchCount;
        static bool running, batching;
        static int live;                    // shots this frame (the next frame batches from From)
        static int ctx = -1, precomputed;   // the shot being resolved with the jobs' answers; how many have them
        static readonly List<Gun.Rock> rockList = new List<Gun.Rock>();
        static readonly Collider[] syncProbe = new Collider[1];
        static readonly Vector3 SyncProbeAt = new Vector3(0f, -1e7f, 0f);

        // Persistent, grown on demand, disposed on the reset and on quitting (leaving Play mode).
        static NativeArray<float3> segFrom, segTo;
        static NativeArray<float4> rocks;
        static NativeArray<int> picks, pickCounts;
        static NativeArray<SpherecastCommand> commands;
        static NativeArray<RaycastHit> results;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Clear();
            running = batching = false;
            live = 0;
            JobFrom = From;
            TestDefer = false;
            LastPrecomputed = 0;
            DisposeNative();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Hook();
            Application.quitting -= DisposeNative;
            Application.quitting += DisposeNative;
        }

        /// <summary>Run right after the scripts' Update, once (the loop outlives Play mode in the Editor).</summary>
        static void Hook()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            if (loop.subSystemList == null) return;
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.Update)) continue;
                var update = loop.subSystemList[i];
                var sub = new List<PlayerLoopSystem>(update.subSystemList ?? new PlayerLoopSystem[0]);
                if (sub.Exists(s => s.type == typeof(BulletBatch))) return;
                int at = sub.FindIndex(s => s.type == typeof(UnityEngine.PlayerLoop.Update.ScriptRunBehaviourUpdate));
                sub.Insert(at < 0 ? sub.Count : at + 1, new PlayerLoopSystem { type = typeof(BulletBatch), updateDelegate = Tick });
                update.subSystemList = sub.ToArray();
                loop.subSystemList[i] = update;
                PlayerLoop.SetPlayerLoop(loop);
                return;
            }
        }

        static void Tick()
        {
            if (!Application.isPlaying) return;
            Run();
            batching = live >= From;
            live = 0;
        }

        // ---- the callers' turn ------------------------------------------------------------------------------------------

        /// <summary>The gun's update of the frame and its rig's visuals (gun.Update + rig.UpdateVisuals): at once, or its
        /// turn in the frame's batch.</summary>
        public static void Update(Gun gun, float dtMs, IReadOnlyList<Target> targets, Target lockTarget, GunRig rig, Camera cam, Vector3 forward)
        {
            if (running || !(batching || TestDefer))
            {
                if (!running && gun.Batchable) live += Live(gun);
                gun.Update(dtMs, targets, lockTarget);
                rig?.UpdateVisuals(dtMs, cam, forward);
                return;
            }
            if (gun.pendingBatch) Settle();   // its second update this frame: the first resolves before
            gun.Tick(dtMs);
            if (entryCount == entries.Length) Array.Resize(ref entries, entryCount * 2);
            int e = entryCount++;
            bool whole = !gun.Batchable;
            entries[e] = new Entry
            {
                gun = gun, rig = rig, cam = cam, forward = forward, dtMs = dtMs, targets = targets, lockTarget = lockTarget,
                whole = whole, shot0 = shotCount, watch0 = watchCount,
            };
            if (whole)
            {
                float limit = gun.FreeLimitMs;
                for (int i = 0; i < gun.bullets.Length; i++)
                {
                    ref var b = ref gun.bullets[i];
                    if (b.timer <= limit) continue;
                    if (watchCount == watched.Length) Array.Resize(ref watched, watchCount * 2);
                    watched[watchCount++] = new Shot { gun = gun, index = i, generation = b.shotGeneration, timer = b.timer, hits = -1 };
                }
            }
            else gun.Step(dtMs, targets, lockTarget, true);   // AddShot for each bullet to test
            entries[e].shotEnd = shotCount;
            entries[e].watchEnd = watchCount;
            gun.pendingBatch = true;
        }

        /// <summary>Gun.Step (defer): bullet 'i' flew from 'from' this frame; its hit test waits for the run.</summary>
        internal static void AddShot(Gun gun, int i, Vector3 from, bool fresh)
        {
            ref var b = ref gun.bullets[i];
            if (shotCount == shots.Length) Array.Resize(ref shots, shotCount * 2);
            shots[shotCount++] = new Shot
            {
                gun = gun, index = i, generation = b.shotGeneration, timer = b.timer, from = from, to = b.position, fresh = fresh, hits = -1,
            };
            live++;
        }

        static int Live(Gun gun)
        {
            int n = 0;
            for (int i = 0; i < gun.bullets.Length; i++) if (gun.IsActive(i)) n++;
            return n;
        }

        /// <summary>The deferred guns resolve now, in their order (nothing when none waits or the run is under way).</summary>
        public static void Settle()
        {
            if (entryCount > 0 && !running) Run();
        }

        // ---- the run ----------------------------------------------------------------------------------------------------

        internal static void Run()
        {
            if (running || entryCount == 0) return;
            running = true;
            precomputed = 0;
            try
            {
                for (int s = 0; s < shotCount; s++) Mark(ref shots[s]);
                for (int w = 0; w < watchCount; w++) Mark(ref watched[w]);
                if (shotCount > 0 && shotCount >= JobFrom)
                {
                    try { precomputed = Precompute(); }
                    catch (Exception x) { precomputed = 0; Debug.LogException(x); }   // (the managed way for all)
                }
                LastPrecomputed = precomputed;
                for (int e = 0; e < entryCount; e++) Resolve(ref entries[e]);
            }
            finally
            {
                for (int e = 0; e < entryCount; e++) entries[e].gun.pendingBatch = false;
                Clear();
                running = false;
            }
        }

        static void Clear()
        {
            for (int e = 0; e < entryCount; e++) if (entries[e].gun != null) entries[e].gun.pendingBatch = false;
            Array.Clear(entries, 0, entryCount);
            Array.Clear(shots, 0, shotCount);
            Array.Clear(watched, 0, watchCount);
            entryCount = shotCount = watchCount = 0;
            rockList.Clear();
            ctx = -1;
            precomputed = 0;
        }

        /// <summary>Cleared since its gun's turn by something else than the batch (GunRig.HideAll): its gun's update came
        /// before that, so it still runs (Restore) and the bullet is cleared again after (Reclear).</summary>
        static void Mark(ref Shot s)
        {
            ref var b = ref s.gun.bullets[s.index];
            s.cleared = b.shotGeneration == s.generation && b.timer <= -1e8f;
        }

        static void Restore(Shot[] list, int from, int to)
        {
            for (int s = from; s < to; s++) if (list[s].cleared) list[s].gun.bullets[list[s].index].timer = list[s].timer;
        }

        static void Reclear(Shot[] list, int from, int to)
        {
            for (int s = from; s < to; s++)
            {
                if (!list[s].cleared) continue;
                ref var b = ref list[s].gun.bullets[list[s].index];
                if (b.shotGeneration == list[s].generation) b.timer = -1e9f;
            }
        }

        static void Resolve(ref Entry e)
        {
            var gun = e.gun;
            gun.pendingBatch = false;
            try
            {
                Restore(shots, e.shot0, e.shotEnd);
                Restore(watched, e.watch0, e.watchEnd);
                if (e.whole) gun.Step(e.dtMs, e.targets, e.lockTarget, false);
                else
                {
                    gun.TickEcho(e.dtMs);
                    for (int s = e.shot0; s < e.shotEnd; s++)
                    {
                        ref var sh = ref shots[s];
                        ref var b = ref gun.bullets[sh.index];
                        if (b.shotGeneration != sh.generation || b.timer <= -1e8f) continue;   // gone since (an earlier hit's handler)
                        ctx = s < precomputed ? s : -1;
                        gun.TestShot(sh.index, ref b, e.targets, sh.from, sh.fresh, e.dtMs);
                        ctx = -1;
                    }
                }
            }
            catch (Exception x) { Debug.LogException(x); }
            finally
            {
                ctx = -1;
                Reclear(shots, e.shot0, e.shotEnd);
                Reclear(watched, e.watch0, e.watchEnd);
            }
            try { e.rig?.UpdateVisuals(e.dtMs, e.cam, e.forward); }
            catch (Exception x) { Debug.LogException(x); }
        }

        /// <summary>Every queued segment's hull sweep and asteroid picks, on the worker threads; the shots answered.</summary>
        static int Precompute()
        {
            int n = shotCount;
            Ensure(ref segFrom, n);
            Ensure(ref segTo, n);
            Ensure(ref pickCounts, n);
            Ensure(ref picks, n * RockSlots);
            for (int s = 0; s < n; s++)
            {
                segFrom[s] = shots[s].from;
                segTo[s] = shots[s].to;
                shots[s].hits = -1;
            }
            rockList.Clear();
            rockList.AddRange(Gun.Rocks());   // (FirstAsteroid's list of this frame)
            bool hulls = HullCollision.Any;
            JobHandle rockJob = default, castJob = default;
            try
            {
                if (rockList.Count > 0)
                {
                    Ensure(ref rocks, rockList.Count);
                    for (int k = 0; k < rockList.Count; k++)
                    {
                        var r = rockList[k];
                        rocks[k] = new float4(r.centre.x, r.centre.y, r.centre.z, r.radius);
                    }
                    rockJob = new RockJob
                    {
                        from = segFrom, to = segTo, rocks = rocks.GetSubArray(0, rockList.Count), picks = picks, counts = pickCounts,
                    }.Schedule(n, 16);
                }
                if (hulls)
                {
                    HullCollision.Overlap(SyncProbeAt, 0f, syncProbe);   // HullCollision's once-a-frame transform sync (its Sync is private)
                    Ensure(ref commands, n);
                    Ensure(ref results, n * MaxHits);
                    var scene = Physics.defaultPhysicsScene;
                    var query = new QueryParameters(HullCollision.HullMask, false, QueryTriggerInteraction.Ignore, Physics.queriesHitBackfaces);
                    for (int s = 0; s < n; s++)
                    {
                        // HullCollision.Cast's own sweep: the same direction and length to the bit.
                        var d = shots[s].to - shots[s].from;
                        float len = d.magnitude;
                        commands[s] = len < 1e-5f ? new SpherecastCommand(scene, shots[s].from, Gun.HullShotRadius, Vector3.forward, query, 0f)
                                                  : new SpherecastCommand(scene, shots[s].from, Gun.HullShotRadius, d / len, query, len);
                    }
                    castJob = SpherecastCommand.ScheduleBatch(commands.GetSubArray(0, n), results.GetSubArray(0, n * MaxHits), 16, MaxHits);
                }
            }
            finally { JobHandle.CombineDependencies(rockJob, castJob).Complete(); }
            if (hulls) for (int s = 0; s < n; s++) shots[s].hits = UsableHits(s);
            return n;
        }

        /// <summary>Shot 's''s sweep hits when they answer exactly what the managed cast would: -1 for a path too short to
        /// sweep, a full set (maybe more than the slots), or two hits at the same distance (the managed buffer's order picks).</summary>
        static int UsableHits(int s)
        {
            if ((shots[s].to - shots[s].from).magnitude < 1e-5f) return -1;
            int at = s * MaxHits, n = 0;
            while (n < MaxHits && results[at + n].collider != null) n++;
            if (n == MaxHits) return -1;
            for (int k = 1; k < n; k++)
            {
                float dk = results[at + k].distance;
                for (int j = 0; j < k; j++) if (results[at + j].distance == dk) return -1;
            }
            return n;
        }

        static void Ensure<T>(ref NativeArray<T> a, int n) where T : struct
        {
            if (a.IsCreated && a.Length >= n) return;
            if (a.IsCreated) a.Dispose();
            a = new NativeArray<T>(Mathf.NextPowerOfTwo(Mathf.Max(n, 64)), Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        }

        internal static void DisposeNative()
        {
            if (segFrom.IsCreated) segFrom.Dispose();
            if (segTo.IsCreated) segTo.Dispose();
            if (rocks.IsCreated) rocks.Dispose();
            if (picks.IsCreated) picks.Dispose();
            if (pickCounts.IsCreated) pickCounts.Dispose();
            if (commands.IsCreated) commands.Dispose();
            if (results.IsCreated) results.Dispose();
        }

        // ---- the answers Gun's hit tests take ----------------------------------------------------------------------------

        static bool Current(Vector3 from, Vector3 to) => ctx >= 0 && from.Equals(shots[ctx].from) && to.Equals(shots[ctx].to);

        static int CurrentHits(Vector3 from, Vector3 to, float radius) => radius == Gun.HullShotRadius && Current(from, to) ? shots[ctx].hits : -1;

        /// <summary>HullCollision.CastScenery, from the run's sweep when it is this shot's.</summary>
        internal static bool CastScenery(Vector3 from, Vector3 to, float radius, out Vector3 point, out HullBody body)
        {
            body = null;
            int n = CurrentHits(from, to, radius);
            if (n < 0) return HullCollision.CastScenery(from, to, radius, out point, out body);
            // HullCollision.CastScenery's choice over the same hits (keep in step).
            point = to;
            float best = float.MaxValue;
            for (int i = ctx * MaxHits, end = i + n; i < end; i++)
            {
                var h = results[i];
                if (h.distance >= best) continue;
                var c = h.collider;
                if (c == null || !c.gameObject.activeInHierarchy) continue;   // (gone from the scene since the sweep)
                var b = HullCollision.BodyOf(c);
                if (b == null || b.target != null || !b.Collides || !HullCollision.Shown(c)) continue;
                body = b;
                best = h.distance;
                point = h.distance > 0f ? h.point : from;
            }
            return best < float.MaxValue;
        }

        /// <summary>HullCollision.Cast, from the run's sweep when it is this shot's.</summary>
        internal static bool Cast(Vector3 from, Vector3 to, float radius, Func<Target, bool> valid, out Target target, out Vector3 point)
        {
            int n = CurrentHits(from, to, radius);
            if (n < 0) return HullCollision.Cast(from, to, radius, valid, out target, out point);
            // HullCollision.Cast's choice over the same hits (keep in step).
            target = null;
            point = to;
            float best = float.MaxValue;
            for (int i = ctx * MaxHits, end = i + n; i < end; i++)
            {
                var h = results[i];
                if (h.distance >= best) continue;
                var c = h.collider;
                if (c == null || !c.gameObject.activeInHierarchy) continue;
                var b = HullCollision.BodyOf(c);
                if (b == null || b.target == null || !b.Collides || !valid(b.target) || !HullCollision.Shown(c)) continue;
                best = h.distance;
                target = b.target;
                point = h.distance > 0f ? h.point : from;
            }
            return target != null;
        }

        /// <summary>Gun.FirstAsteroid: how many rocks the job picked for this shot's path (their slots from 'start'), -1 =
        /// walk them all (not this shot's path, or more than its slots).</summary>
        internal static int RockPicks(Vector3 from, Vector3 to, out int start)
        {
            start = 0;
            if (!Current(from, to)) return -1;
            if (rockList.Count == 0) return 0;
            int n = pickCounts[ctx];
            if (n > RockSlots) return -1;
            start = ctx * RockSlots;
            return n;
        }

        internal static Gun.Rock PickedRock(int slot) => rockList[picks[slot]];

        /// <summary>Tests: the job's picks for these paths and spheres (xyz centre, w radius): 'counts' per path (past
        /// 'slots' = too many to list), the picks from path * slots.</summary>
        internal static int[] PickRocks(Vector3[] from, Vector3[] to, Vector4[] spheres, out int[] counts, out int slots)
        {
            int n = from.Length;
            slots = RockSlots;
            Ensure(ref segFrom, n);
            Ensure(ref segTo, n);
            Ensure(ref pickCounts, n);
            Ensure(ref picks, n * RockSlots);
            Ensure(ref rocks, spheres.Length);
            for (int s = 0; s < n; s++) { segFrom[s] = from[s]; segTo[s] = to[s]; }
            for (int k = 0; k < spheres.Length; k++) rocks[k] = spheres[k];
            new RockJob { from = segFrom, to = segTo, rocks = rocks.GetSubArray(0, spheres.Length), picks = picks, counts = pickCounts }
                .Schedule(n, 16).Complete();
            counts = new int[n];
            var all = new int[n * RockSlots];
            for (int s = 0; s < n; s++) counts[s] = pickCounts[s];
            for (int k = 0; k < all.Length; k++) all[k] = picks[k];
            return all;
        }

        /// <summary>Per path, the asteroids (xyz centre, w radius) it may enter, in their order: every one Gun.Enters takes
        /// and a few more (a margin over float error; the managed test decides).</summary>
        [BurstCompile(CompileSynchronously = true)]
        struct RockJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float3> from, to;
            [ReadOnly] public NativeArray<float4> rocks;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<int> picks;   // RockSlots per path
            [WriteOnly] public NativeArray<int> counts;

            public void Execute(int s)
            {
                float3 a = from[s], ab = to[s] - a;
                float len2 = math.lengthsq(ab);
                int n = 0, at = s * RockSlots;
                for (int k = 0; k < rocks.Length; k++)
                {
                    float4 r = rocks[k];
                    float3 c = r.xyz;
                    float t = len2 > 1e-12f ? math.saturate(math.dot(c - a, ab) / len2) : 0f;
                    float reach = math.abs(r.w) * 1.001f + 0.5f;
                    if (math.distancesq(a + ab * t, c) > reach * reach) continue;
                    if (n < RockSlots) picks[at + n] = k;
                    n++;
                }
                counts[s] = n;
            }
        }
    }
}
