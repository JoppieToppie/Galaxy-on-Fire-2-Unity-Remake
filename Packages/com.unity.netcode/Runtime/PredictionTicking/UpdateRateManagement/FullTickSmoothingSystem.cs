using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Burst.CompilerServices;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode.NetcodeTime;
using Unity.Transforms;

namespace Unity.Netcode
{
    /// <summary>
    /// Signals that Netcode smooths this ghost's <see cref="LocalToWorld"/> between its last two full ticks (<see cref="BaseGhostSettings.FullTickSmoothing"/>).
    /// Present on every ghost of a single-world host that enabled it, and on client predicted instances when the prediction loop only runs full ticks
    /// (<see cref="NetcodeConfig.PartialTickMode.FullTicksOnly"/>). Interpolated client instances don't carry it (the WriteGroup would take them out of <see cref="LocalToWorldSystem"/> for nothing),
    /// and with <see cref="NetcodeConfig.PartialTickMode.PartialTicks"/> client prefabs are stripped of it at runtime (prediction already moves them every frame, no need for per frame smoothing there).
    /// Can be stripped in the GhostAuthoring component or by disabling this component.
    /// Note: This WriteGroup overrides smoothing applied by Unity.Physics.
    /// </summary>
#pragma warning disable 0618 // Write groups are obsolete. They will be removed in a future release.
    [WriteGroup(typeof(LocalToWorld))]
#pragma warning restore 0618
    public struct NetcodeFullTickSmoothLocalToWorld : IComponentData
    {
        internal float3 LastPosition;
        internal float3 CurrentPosition;
        internal quaternion LastRotation;
        internal quaternion CurrentRotation;
        internal bool HasCache => !math.all(LastRotation.value == 0);
    }

    /// <summary>
    /// Partial ticks don't run on a single-world host, so ghosts need to be interpolated whenever the tick rate is out of sync with the render rate.
    /// The same is true for client-side predicted ghosts when <see cref="NetcodeConfig.PartialTickModeSelection"/> is <see cref="NetcodeConfig.PartialTickMode.FullTicksOnly"/> (refer to <see cref="NetcodeFullTickSmoothLocalToWorld"/>):
    /// after the prediction loop, their LocalTransform holds the last full tick state.
    /// Not to be confused with prediction error smoothing (<see cref="GhostPredictionSmoothing"/>, spreads server corrections over ticks) or
    /// prediction switching smoothing (<see cref="SwitchPredictionSmoothing"/>, blends the interpolated/predicted handover). Both compose with this one.
    /// Note: This adds roughly one <see cref="ClientServerTickRate.SimulationTickRate"/> tick of input latency to the interpolated visuals.
    /// </summary>
    /// <remarks>
    /// This needs to interpolate transforms before the LocalToWorld system runs, so that children world positions are updated correctly.
    /// LocalTransform - which isn't modified here - needs to be set to the authoritative value before the GhostSendSystem runs,
    /// which runs after transform group.
    /// So: IF we were to interpolate LocalTransform, we'd need to do: <c>interpolate LocalTransform -> update LocalToWorld -> revert change to LocalTransform -> send</c>.
    /// Instead, we do the same as the prediction switch smoothing, where we just smooth the LocalToWorld directly, and we don't touch the LocalTransform.
    /// </remarks>
    [UpdateInGroup(typeof(TransformSystemGroup), OrderFirst = true)]
    [UpdateBefore(typeof(LocalToWorldSystem))]
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [BurstCompile]
    internal partial struct FullTickSmoothingSystem : ISystem
    {
        private EntityQuery m_ToInterpolateQuery;
        private NetworkTick m_LastCapturedTick;
        private int m_CapturedSpan; // ticks between the two captured full ticks

        public void OnCreate(ref SystemState state)
        {
            if (!state.WorldUnmanaged.IsClient())
            {
                // dedicated servers don't render, no smoothing needed.
                state.Enabled = false;
                return;
            }

            m_CapturedSpan = 1;
            m_ToInterpolateQuery = state.GetEntityQuery(new EntityQueryBuilder(Allocator.Temp).WithAll<GhostInstance, LocalTransform, LocalToWorld, NetcodeFullTickSmoothLocalToWorld>());
            state.RequireForUpdate(m_ToInterpolateQuery);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var networkTime = SystemAPI.GetSingleton<NetworkTime>();
            var isHost = state.WorldUnmanaged.IsHost();

            // TODO - Can't do change filtering the normal way, as we want this to run also in frames where before/after are the same, to interpolate slowly towards the after.
            // Instead, we'd want to store a list of changed chunks ONLY when the prediction group runs, then operate on those.

            // Both capture once per new full tick and display one tick behind: fraction 0 right after a capture, then progress towards the captured tick.
            bool captureCache;
            float lerpFraction;
            var lastFullTick = networkTime.ServerTick;
            if (isHost)
            {
                captureCache = !networkTime.IsOffFrame;
                lerpFraction = networkTime.InterpolationTickFraction;
            }
            else
            {
                // Rollbacks re-predict already captured ticks: the pair only shifts on a different full tick (!= rather than IsNewerThan, ticks go down after reconnecting
                // to another server). Corrections thus blend in over the next tick instead of snapping.
                // ServerTick is invalid until the first snapshot arrives.
                captureCache = false;
                if (networkTime.ServerTick.IsValid)
                {
                    if (networkTime.IsPartialTick)
                        lastFullTick.Subtract(1);
                    captureCache = lastFullTick != m_LastCapturedTick;
                }
                // the raw ServerTickFraction (1 on full tick frames) would show the freshly captured tick, then jump back on the next partial frame
                lerpFraction = networkTime.IsPartialTick ? networkTime.ServerTickFraction : 0f;
            }
            if (captureCache)
            {
                // A frame can complete several ticks (render rate below tick rate, hitches, batching), the pair then spans all of them
                m_CapturedSpan = m_LastCapturedTick.IsValid && lastFullTick.IsNewerThan(m_LastCapturedTick) ? lastFullTick.TicksSince(m_LastCapturedTick) : 1;
                m_LastCapturedTick = lastFullTick;
            }
            lerpFraction = (m_CapturedSpan - 1 + lerpFraction) / m_CapturedSpan;

            state.Dependency = new CacheAndInterpolateLocalToWorldsJob
            {
                CaptureCache = captureCache,
                CapturedSpan = m_CapturedSpan,
                LerpFraction = lerpFraction,
                SmoothingHandleRW = SystemAPI.GetComponentTypeHandle<NetcodeFullTickSmoothLocalToWorld>(isReadOnly: false),
                PostTransformMatrixTypeHandleRO = SystemAPI.GetComponentTypeHandle<PostTransformMatrix>(isReadOnly: true),
                LocalTransformTypeHandleRO = SystemAPI.GetComponentTypeHandle<LocalTransform>(isReadOnly: true),
                LocalToWorldTypeHandleRW = SystemAPI.GetComponentTypeHandle<LocalToWorld>(isReadOnly: false),
            }.ScheduleParallel(m_ToInterpolateQuery, state.Dependency);

            // TODO - for GameObjects, interpolate the GO transform directly.
            // TODO - Possibly allow customization i.e. via relevancy.
        }

        /// <summary>
        /// Job that smoothes the ghost entities LocalToWorld's between the last two simulated full ticks.
        /// </summary>
        [BurstCompile]
        public unsafe struct CacheAndInterpolateLocalToWorldsJob : IJobChunk
        {
            public bool CaptureCache; // a new full tick was simulated this frame
            public int CapturedSpan; // ticks between the two captured full ticks
            public float LerpFraction;
            [ReadOnly] public ComponentTypeHandle<LocalTransform> LocalTransformTypeHandleRO;
            [ReadOnly] public ComponentTypeHandle<PostTransformMatrix> PostTransformMatrixTypeHandleRO;
            public ComponentTypeHandle<NetcodeFullTickSmoothLocalToWorld> SmoothingHandleRW;
            public ComponentTypeHandle<LocalToWorld> LocalToWorldTypeHandleRW;

            [BurstCompile]
            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var chunkLocalTransforms = (LocalTransform*)chunk.GetRequiredComponentDataPtrRO(ref LocalTransformTypeHandleRO);
                var chunkLocalToWorlds = (LocalToWorld*)chunk.GetRequiredComponentDataPtrRW(ref LocalToWorldTypeHandleRW);
                var chunkPostTransformMatrices = (PostTransformMatrix*)chunk.GetComponentDataPtrRO(ref PostTransformMatrixTypeHandleRO);

                var cache = (NetcodeFullTickSmoothLocalToWorld*)chunk.GetRequiredComponentDataPtrRW(ref SmoothingHandleRW);
                var entityIt = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
                if (chunkPostTransformMatrices != null)
                {
                    while (entityIt.NextEntityIndex(out var entityIndex))
                    {
                        Interpolate(entityIndex, chunkLocalTransforms, ref cache[entityIndex], out var newTransform);
                        chunkLocalToWorlds[entityIndex].Value = math.mul(newTransform.ToMatrix(), chunkPostTransformMatrices[entityIndex].Value);
                    }
                }
                else
                {
                    while (entityIt.NextEntityIndex(out var entityIndex))
                    {
                        Interpolate(entityIndex, chunkLocalTransforms, ref cache[entityIndex], out var newTransform);
                        chunkLocalToWorlds[entityIndex].Value = newTransform.ToMatrix();
                    }
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            void Interpolate(int entityIndex, in LocalTransform* chunkLocalTransforms,
                ref NetcodeFullTickSmoothLocalToWorld cache, out LocalTransform worldTransform)
            {
                ref readonly var localTransform = ref chunkLocalTransforms[entityIndex];
                worldTransform = localTransform;
                bool distanceIsWithinMargin = false;

                if (Hint.Unlikely(!cache.HasCache))
                {
                    cache.LastPosition = cache.CurrentPosition = localTransform.Position;
                    cache.LastRotation = cache.CurrentRotation = localTransform.Rotation;
                }
                else if (CaptureCache)
                {
                    // Interpolation has a hard distance limit per tick. It works the same as GhostField.MaxSmoothingDistance.
                    var maxSmoothingDistance = 5f * CapturedSpan; // TODO - Improve when teleportation is a first class feature.
                    distanceIsWithinMargin = math.distancesq(worldTransform.Position, cache.CurrentPosition) < maxSmoothingDistance * maxSmoothingDistance;
                    cache.LastPosition = distanceIsWithinMargin ? cache.CurrentPosition : localTransform.Position;
                    cache.LastRotation = distanceIsWithinMargin ? cache.CurrentRotation : localTransform.Rotation;

                    cache.CurrentPosition = localTransform.Position;
                    cache.CurrentRotation = localTransform.Rotation;
                }
                worldTransform.Position = math.lerp(cache.LastPosition, cache.CurrentPosition, LerpFraction);
                worldTransform.Rotation = math.slerp(cache.LastRotation, cache.CurrentRotation, LerpFraction);
            }
        }
    }
}
