// Spin.cs
// Constant slow rotation (asteroids, background props).
// The enabled ones are turned together by one step in the player loop's Update phase (after the scripts' Update), not an
// Update each (40-80 asteroids an orbit). From JobFrom of them on, a Burst transform job turns them across the worker
// threads; it is completed in the same step, so nothing after it (Mining, hits, the camera) ever reads a half-turned rock.

using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;
using UnityEngine.LowLevel;

namespace GoF2Remake.Visuals
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class Spin : MonoBehaviour
    {
        [Tooltip("Degrees per second around each local axis.")]
        public Vector3 degreesPerSecond = new Vector3(0f, 3f, 0f);

        /// <summary>Fewer enabled spins than this turn on the main thread (a job's overhead isn't worth it).</summary>
        public const int JobFrom = 16;

        static readonly List<Spin> enabledSpins = new List<Spin>();
        int index = -1;

        // The job's copy of enabledSpins: rebuilt only when membership changed (dirty); the rates are refilled each step,
        // as degreesPerSecond may be changed on an enabled spin (PartAnimation).
        static TransformAccessArray transforms;
        static NativeArray<float3> rates;
        static bool dirty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            enabledSpins.Clear();
            DisposeNative();
        }

        void OnEnable()
        {
            if (enabledSpins.Count == 0) Hook();
            index = enabledSpins.Count;
            enabledSpins.Add(this);
            dirty = true;
        }

        void OnDisable()
        {
            dirty = true;
            if (index < 0 || index >= enabledSpins.Count || enabledSpins[index] != this) enabledSpins.Remove(this);
            else
            {
                int last = enabledSpins.Count - 1;
                var moved = enabledSpins[last];
                enabledSpins[index] = moved;
                moved.index = index;
                enabledSpins.RemoveAt(last);
            }
            index = -1;
            if (enabledSpins.Count == 0) DisposeNative();   // also on leaving Play mode: every Spin is disabled then
        }

        static void Tick()
        {
            if (!Application.isPlaying) return;
            Step(Time.deltaTime);
        }

        /// <summary>Turns every enabled spin by dt seconds (the player loop step; public for the tests).</summary>
        public static void Step(float dt)
        {
            int n = enabledSpins.Count;
            if (n < JobFrom)
            {
                DisposeNative();
                for (int i = 0; i < n; i++)
                {
                    var s = enabledSpins[i];
                    var d = s.degreesPerSecond;
                    if (d.x != 0f || d.y != 0f || d.z != 0f) s.transform.Rotate(d * dt, Space.Self);
                }
                return;
            }
            if (dirty || !transforms.isCreated) Rebuild();
            for (int i = 0; i < n; i++) rates[i] = enabledSpins[i].degreesPerSecond;
            new SpinJob { rates = rates, dt = dt }.Schedule(transforms).Complete();
        }

        static void Rebuild()
        {
            DisposeNative();
            int n = enabledSpins.Count;
            var ts = new Transform[n];
            for (int i = 0; i < n; i++) ts[i] = enabledSpins[i].transform;
            transforms = new TransformAccessArray(ts);
            rates = new NativeArray<float3>(n, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            dirty = false;
        }

        static void DisposeNative()
        {
            if (transforms.isCreated) transforms.Dispose();
            if (rates.IsCreated) rates.Dispose();
        }

        /// <summary>Transform.Rotate(d * dt, Space.Self): localRotation * Quaternion.Euler(d * dt), Euler order ZXY.</summary>
        [BurstCompile]
        struct SpinJob : IJobParallelForTransform
        {
            [ReadOnly] public NativeArray<float3> rates;
            public float dt;

            public void Execute(int i, TransformAccess t)
            {
                float3 d = rates[i];
                if (d.x == 0f && d.y == 0f && d.z == 0f) return;
                t.localRotation = math.mul(t.localRotation, quaternion.EulerZXY(math.radians(d * dt)));
            }
        }

        /// <summary>Adds Tick to the end of the player loop's Update phase, once (the loop outlives Play mode in the Editor).</summary>
        static void Hook()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            if (loop.subSystemList == null) return;
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.Update)) continue;
                var update = loop.subSystemList[i];
                var sub = new List<PlayerLoopSystem>(update.subSystemList ?? new PlayerLoopSystem[0]);
                if (sub.Exists(s => s.type == typeof(Spin))) return;
                sub.Add(new PlayerLoopSystem { type = typeof(Spin), updateDelegate = Tick });
                update.subSystemList = sub.ToArray();
                loop.subSystemList[i] = update;
                PlayerLoop.SetPlayerLoop(loop);
                return;
            }
        }
    }
}
