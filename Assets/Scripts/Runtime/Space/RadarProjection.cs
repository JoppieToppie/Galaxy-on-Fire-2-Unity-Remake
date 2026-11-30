// RadarProjection.cs
// CombatRadar's per-target screen projections in one go: the lock loop and AutoSalvage gather the world positions of their
// ships, radar objects, net ships, crates and clouds here on the main thread, project them all at once, then pick from the
// points in the same order as before. From JobThreshold targets on (fleet battles: up to ~860 ships) in a Burst job, below
// it one by one through CombatRadar.ScreenView.OnScreen; the job is OnScreen's math float for float (RadarProjectionTests).

using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace GoF2Remake.Flight
{
    /// <summary>A frame's radar screen points: Add each world position (Skip for an object the loops pass over anyway), then
    /// Project, then read OnScreen by the slot Add returned. Owned by one CombatRadar, which disposes it.</summary>
    internal sealed class RadarProjection : IDisposable
    {
        /// <summary>From this many points on the projection runs as a Burst job.</summary>
        public const int JobThreshold = 32;

        NativeArray<float3> points;
        NativeArray<float4> screen;   // x, y the screen point, z the eye distance (clip w), w 1 = in front and on the screen
        public int Count { get; private set; }

        public void Clear() => Count = 0;

        public int Add(Vector3 world)
        {
            if (Count == points.Length) Grow();
            points[Count] = world;
            return Count++;
        }

        /// <summary>A slot that is never on the screen (NaN fails OnScreen's w > 0 on both paths).</summary>
        public int Skip() => Add(new Vector3(float.NaN, float.NaN, float.NaN));

        public Vector3 Point(int slot) => points[slot];

        public void Project(in CombatRadar.ScreenView view) => Project(view, Count >= JobThreshold);

        internal void Project(in CombatRadar.ScreenView view, bool job)
        {
            if (Count == 0) return;
            if (job)
                new ProjectJob
                {
                    viewProj = view.viewProj, rect = new float4(view.px, view.py, view.pw, view.ph),
                    size = new float2(view.Width, view.Height), points = points, screen = screen,
                }.Schedule(Count, 64).Complete();
            else
                for (int i = 0; i < Count; i++)
                {
                    bool on = view.OnScreen(points[i], out var p);
                    screen[i] = new float4(p.x, p.y, p.z, on ? 1f : 0f);
                }
        }

        /// <summary>The slot's screen point (z the eye distance) and whether it is in front and on the screen.</summary>
        public bool OnScreen(int slot, out Vector3 p)
        {
            var s = screen[slot];
            p = new Vector3(s.x, s.y, s.z);
            return s.w != 0f;
        }

        void Grow()
        {
            int size = Math.Max(64, points.Length * 2);
            var grown = new NativeArray<float3>(size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            if (points.IsCreated)
            {
                NativeArray<float3>.Copy(points, grown, Count);
                points.Dispose();
            }
            if (screen.IsCreated) screen.Dispose();
            points = grown;
            screen = new NativeArray<float4>(size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        }

        public void Dispose()
        {
            if (points.IsCreated) points.Dispose();
            if (screen.IsCreated) screen.Dispose();
            Count = 0;
        }

        // Strict: no FMA contraction or reordering, so the sums round as Matrix4x4 * Vector4's do.
        [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
        struct ProjectJob : IJobParallelFor
        {
            public float4x4 viewProj;
            public float4 rect;   // cam.pixelRect x, y, width, height
            public float2 size;   // Screen.width, height
            [ReadOnly] public NativeArray<float3> points;
            [WriteOnly] public NativeArray<float4> screen;

            public void Execute(int i) => screen[i] = Project(viewProj, rect, size, points[i]);

            /// <summary>CombatRadar.ScreenView.OnScreen: math.mul sums c0 * x + c1 * y + c2 * z + c3 * w per lane, the
            /// order Matrix4x4 * Vector4 sums a row in. (In the Burst struct: PatchWeaver leaves it alone.)</summary>
            static float4 Project(in float4x4 m, float4 rect, float2 size, float3 world)
            {
                float4 c = math.mul(m, new float4(world, 1f));
                float w = c.w;
                float vx = w != 0f ? c.x / w * 0.5f + 0.5f : 0f, vy = w != 0f ? c.y / w * 0.5f + 0.5f : 0f;
                float x = rect.x + vx * rect.z, y = rect.y + vy * rect.w;
                bool on = w > 0f && x >= 0f && y >= 0f && x <= size.x && y <= size.y;
                return new float4(x, y, w, on ? 1f : 0f);
            }
        }
    }
}
