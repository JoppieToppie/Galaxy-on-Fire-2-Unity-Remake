using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Netcode.EntitiesInternalAccess;
using Unity.Netcode.NetcodeTime;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using Object = UnityEngine.Object;

namespace Unity.Netcode
{
#if UNITY_EDITOR
    internal struct GhostSpawnSystemAnalytics : IComponentData
    {
        public int TotalSpawnCount;
        public int GhostObjectSpawnCount;
    }
#endif

    /// <summary>
    /// <para>
    /// System responsible for spawning all the ghost entities for the client world.
    /// </para>
    /// <para>
    /// When a ghost snapshot is received from the server, the <see cref="GhostReceiveSystem"/> add a spawning request to the <see cref="GhostSpawnBuffer"/>.
    /// After the spawning requests has been classified (see <see cref="GhostSpawnClassificationSystem"/>),
    /// the <see cref="GhostSpawnSystem"/> start processing the spawning queue.
    /// </para>
    /// <para>
    /// Based on the spawning (<see cref="GhostSpawnBuffer.Type"/>), the requests are handled quite differently.
    /// </para>
    /// <para>When the mode is set to <see cref="GhostSpawnBuffer.Type.Interpolated"/>, the ghost creation is delayed
    /// until the <see cref="NetworkTime.InterpolationTick"/> match (or is greater) the actual spawning tick on the server.
    /// A temporary entity, holding the spawning information, the received snapshot data from the server, and tagged with the <see cref="PendingSpawnPlaceholder"/>
    /// is created. The entity will exists until the real ghost instance is spawned (or a de-spawn request has been received),
    /// and its sole purpose of receiving new incoming snapshots (even though they are not applied to the entity, since it is not a real ghost).
    /// </para>
    /// <para>
    /// When the mode is set to <see cref="GhostSpawnBuffer.Type.Predicted"/>, a new ghost instance in spawned immediately if the
    /// current simulated <see cref="NetworkTime.ServerTick"/> is greater or equals the spawning tick reported by the server.
    /// This condition is usually the norm, since the client timeline (the current simulated tick) should be ahead of the server.
    /// </para>
    /// <para>
    /// Otherwise, the ghost creation is delayed until the the <see cref="NetworkTime.ServerTick"/> is greater or equals the required spawning tick.
    /// Like to interpolated ghost, a temporary placeholder entity is created to hold spawning information and for holding new received snapshots.
    /// </para>
    /// </summary>
    [BurstCompile]
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ThinClientSimulation)]
    [UpdateInGroup(typeof(GhostSpawnSystemGroup))]
    [MovedFrom(true, "Unity.NetCode")]
    public partial struct GhostSpawnSystem : ISystem
    {
        struct DelayedSpawnGhost
        {
            public int ghostId;
            public int ghostType;
            public NetworkTick clientSpawnTick;
            public NetworkTick serverSpawnTick;
            public Entity oldEntity;
            public Entity predictedSpawnEntity;
        }
        NativeQueue<DelayedSpawnGhost> m_DelayedInterpolatedGhostSpawnQueue;
        NativeQueue<DelayedSpawnGhost> m_DelayedPredictedGhostSpawnQueue;

        EntityQuery m_InGameGroup;
        EntityQuery m_InstanceCount;
#if UNITY_EDITOR
        /// <summary>
        /// Analytics counter for the number of GhostObject spawns that have already been predicted by the client.
        /// If a GhostObject wasn't already predicted to be spawned, they will be counted by the <see cref="GhostGameObjectSpawnSystem"/>
        /// Client-side predicted spawns are missed by that system and so need to be counted separately.
        /// </summary>
        int m_PredictedGhostObjectSpawnCount;
#endif

        /// <inheritdoc/>
        public void OnCreate(ref SystemState state)
        {
            if (state.WorldUnmanaged.IsHost())
            {
                state.Enabled = false;
                return;
            }
            m_DelayedInterpolatedGhostSpawnQueue = new NativeQueue<DelayedSpawnGhost>(Allocator.Persistent);
            m_DelayedPredictedGhostSpawnQueue = new NativeQueue<DelayedSpawnGhost>(Allocator.Persistent);
            m_InGameGroup = state.GetEntityQuery(ComponentType.ReadOnly<NetworkStreamInGame>());
            m_InstanceCount = state.GetEntityQuery(ComponentType.ReadOnly<GhostInstance>(), ComponentType.ReadWrite<Simulate>(), ComponentType.Exclude<PendingSpawnPlaceholder>());

            var ent = state.EntityManager.CreateEntity();
            state.EntityManager.SetName(ent, "GhostSpawnQueue-Singleton");
            EntitiesStaticInternalAccessBursted.SetHideInHierarchy(state.EntityManager, ent);
            state.EntityManager.AddComponentData(ent, default(GhostSpawnQueue));
            state.EntityManager.AddBuffer<GhostSpawnBuffer>(ent);
            state.EntityManager.AddBuffer<SnapshotDataBuffer>(ent);
#if UNITY_EDITOR
            var analyticsEntity = state.EntityManager.CreateSingleton<GhostSpawnSystemAnalytics>();
            EntitiesStaticInternalAccessBursted.SetHideInHierarchy(state.EntityManager, analyticsEntity);
#endif
            state.RequireForUpdate<GhostCollection>();
            state.RequireForUpdate<GhostSpawnQueue>();
        }

        /// <inheritdoc/>
        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            state.CompleteDependency();
            m_DelayedPredictedGhostSpawnQueue.Dispose();
            m_DelayedInterpolatedGhostSpawnQueue.Dispose();
        }

        Entity SpawnGhost(ref SystemState state, Entity predictedEntity, int type, NativeArray<GhostCollectionPrefab> prefabs)
        {
            if (predictedEntity != Entity.Null && state.EntityManager.Exists(predictedEntity))
            {
#if UNITY_EDITOR
                // Predicted spawns don't go through GhostGameObjectSpawnSystem
                if (state.EntityManager.HasComponent<GhostGameObjectLink>(prefabs[type].GhostPrefab))
                    m_PredictedGhostObjectSpawnCount++;
#endif
                return predictedEntity;
            }
            var spawnedEntity = state.EntityManager.Instantiate(prefabs[type].GhostPrefab);
            return spawnedEntity;
        }

        /// <inheritdoc/>
        [BurstCompile]
        public unsafe void OnUpdate(ref SystemState state)
        {
            state.Dependency.Complete(); // For ghost map access
            if (state.WorldUnmanaged.IsThinClient())
                return;
            var stateEntityManager = state.EntityManager;
            var networkTime = SystemAPI.GetSingleton<NetworkTime>();
            var interpolationTargetTick = networkTime.InterpolationTick;
            if (networkTime.InterpolationTickFraction < 1 && interpolationTargetTick.IsValid)
                interpolationTargetTick.Decrement();
            var predictionTargetTick = networkTime.ServerTick;
            var prefabsEntity = SystemAPI.GetSingletonEntity<GhostCollection>();
            var prefabs = stateEntityManager.GetBuffer<GhostCollectionPrefab>(prefabsEntity).ToNativeArray(Allocator.Temp);

            ref var ghostCount = ref SystemAPI.GetSingletonRW<GhostCount>().ValueRW;
            var ghostSpawnEntity = SystemAPI.GetSingletonEntity<GhostSpawnQueue>();
            var ghostSpawnBufferComponent = stateEntityManager.GetBuffer<GhostSpawnBuffer>(ghostSpawnEntity);
            var snapshotDataBufferComponent = stateEntityManager.GetBuffer<SnapshotDataBuffer>(ghostSpawnEntity);

            //Avoid adding new ghost if the stream is not in game
            if (m_InGameGroup.IsEmptyIgnoreFilter)
            {
                ghostSpawnBufferComponent.ResizeUninitialized(0);
                snapshotDataBufferComponent.ResizeUninitialized(0);
                m_DelayedPredictedGhostSpawnQueue.Clear();
                m_DelayedInterpolatedGhostSpawnQueue.Clear();
                return;
            }

            var ghostSpawnBuffer = ghostSpawnBufferComponent.ToNativeArray(Allocator.Temp);
            var snapshotDataBuffer = snapshotDataBufferComponent.ToNativeArray(Allocator.Temp);
            ghostSpawnBufferComponent.ResizeUninitialized(0);
            snapshotDataBufferComponent.ResizeUninitialized(0);

            var spawnedGhosts = new NativeList<SpawnedGhostMapping>(16, Allocator.Temp);
            var nonSpawnedGhosts = new NativeList<NonSpawnedGhostMapping>(16, Allocator.Temp);
#if UNITY_EDITOR
            var spawnedGhostCount = 0;
#endif
            var ghostCollectionSingleton = SystemAPI.GetSingletonEntity<GhostCollection>();
            for (int i = 0; i < ghostSpawnBuffer.Length; ++i)
            {
                var ghost = ghostSpawnBuffer[i];
                Entity entity = Entity.Null;
                byte* snapshotData = null;

                var ghostTypeCollection = stateEntityManager.GetBuffer<GhostCollectionPrefabSerializer>(ghostCollectionSingleton);
                var snapshotSize = ghostTypeCollection[ghost.GhostType].SnapshotSize;
                var snapshotHistorySize = ghostTypeCollection[ghost.GhostType].SnapshotHistorySize;
                bool hasBuffers = ghostTypeCollection[ghost.GhostType].NumBuffers > 0;

                if (ghost.SpawnType == GhostSpawnBuffer.Type.Interpolated)
                {
                    entity = AddToDelayedSpawnQueue(ref stateEntityManager, m_DelayedInterpolatedGhostSpawnQueue, ghost, ref snapshotDataBuffer, ghostTypeCollection);
                    nonSpawnedGhosts.Add(new NonSpawnedGhostMapping { ghostId = ghost.GhostID, entity = entity });
                }
                else if (ghost.SpawnType == GhostSpawnBuffer.Type.Predicted)
                {
                    // can it be spawned immediately?
                    if (!ghost.ClientSpawnTick.IsNewerThan(predictionTargetTick))
                    {
                        if (prefabs[ghost.GhostType].GhostPrefab == Entity.Null)
                        {
                            entity = AddToDelayedSpawnQueue(ref stateEntityManager, m_DelayedPredictedGhostSpawnQueue, ghost, ref snapshotDataBuffer, ghostTypeCollection);
                            nonSpawnedGhosts.Add(new NonSpawnedGhostMapping { ghostId = ghost.GhostID, entity = entity });
                            continue;
                        }
                        // Spawn directly
                        entity = SpawnGhost(ref state, ghost.PredictedSpawnEntity, ghost.GhostType, prefabs);
                        if(stateEntityManager.HasComponent<PredictedGhostSpawnRequest>(entity))
                            stateEntityManager.RemoveComponent<PredictedGhostSpawnRequest>(entity);
                        if (stateEntityManager.HasComponent<GhostPrefabMetaData>(entity))
                        {
                            ref var toRemove = ref stateEntityManager.GetComponentData<GhostPrefabMetaData>(entity).Value.Value.DisableOnPredictedClient;
                            //Need copy because removing component will invalidate the buffer pointer, since introduce structural changes
                            var linkedEntityGroup = stateEntityManager.GetBuffer<LinkedEntityGroup>(entity).ToNativeArray(Allocator.Temp);
                            for (int rm = 0; rm < toRemove.Length; ++rm)
                            {
                                var compType = ComponentType.ReadWrite(TypeManager.GetTypeIndexFromStableTypeHash(toRemove[rm].StableHash));
                                stateEntityManager.RemoveComponent(linkedEntityGroup[toRemove[rm].EntityIndex].Value, compType);
                            }
                        }
                        stateEntityManager.SetComponentData(entity, new GhostInstance {ghostId = ghost.GhostID, ghostType = ghost.GhostType, spawnTick = ghost.ServerSpawnTick});
                        if (PrespawnHelper.IsPrespawnGhostId(ghost.GhostID))
                            ConfigurePrespawnGhost(ref stateEntityManager, entity, ghost);
                        var newBuffer = stateEntityManager.GetBuffer<SnapshotDataBuffer>(entity);
                        newBuffer.ResizeUninitialized(snapshotSize * snapshotHistorySize);
                        snapshotData = (byte*)newBuffer.GetUnsafePtr();
                        stateEntityManager.SetComponentData(entity, new SnapshotData{SnapshotSize = snapshotSize, SnapshotHistorySize = snapshotHistorySize, LatestIndex = 0});
                        spawnedGhosts.Add(new SpawnedGhostMapping{ghost = new SpawnedGhost{ghostId = ghost.GhostID, spawnTick = ghost.ServerSpawnTick}, entity = entity});

                        UnsafeUtility.MemClear(snapshotData, snapshotSize * snapshotHistorySize);
                        UnsafeUtility.MemCpy(snapshotData, (byte*)snapshotDataBuffer.GetUnsafeReadOnlyPtr() + ghost.DataOffset, snapshotSize);
                        if (hasBuffers)
                        {
                            //Resize and copy the associated dynamic buffer snapshot data
                            var snapshotDynamicBuffer = stateEntityManager.GetBuffer<SnapshotDynamicDataBuffer>(entity);
                            var dynamicDataCapacity= SnapshotDynamicBuffersHelper.CalculateBufferCapacity(ghost.DynamicDataSize, out var _, snapshotHistorySize);
                            snapshotDynamicBuffer.ResizeUninitialized((int)dynamicDataCapacity);
                            var dynamicSnapshotData = (byte*)snapshotDynamicBuffer.GetUnsafePtr();
                            if(dynamicSnapshotData == null)
                                throw new InvalidOperationException("snapshot dynamic data buffer not initialized but ghost has dynamic buffer contents");

                            // Update the dynamic data header (uint[snapshotHistorySize]) by writing the used size for the current slot
                            // (for new spawned entity is 0). Is un-necessary to initialize all the header slots to 0 since that information is only used
                            // for sake of delta compression and, because that depend on the acked tick, only initialized and relevant slots are accessed in general.
                            // For more information about the layout, see SnapshotData.cs.
                            ((uint*)dynamicSnapshotData)[0] = ghost.DynamicDataSize;
                            var headerSize = SnapshotDynamicBuffersHelper.GetHeaderSize(snapshotHistorySize);
                            UnsafeUtility.MemCpy(dynamicSnapshotData + headerSize, (byte*)snapshotDataBuffer.GetUnsafeReadOnlyPtr() + ghost.DataOffset + snapshotSize, ghost.DynamicDataSize);
                        }
                    }
                    else
                    {
                        entity = AddToDelayedSpawnQueue(ref stateEntityManager, m_DelayedPredictedGhostSpawnQueue, ghost, ref snapshotDataBuffer, ghostTypeCollection);
                        nonSpawnedGhosts.Add(new NonSpawnedGhostMapping { ghostId = ghost.GhostID, entity = entity });
                    }
                }
            }
            var netDebug = SystemAPI.GetSingleton<NetDebug>();
            ref var ghostEntityMap = ref SystemAPI.GetSingletonRW<SpawnedGhostEntityMap>().ValueRW;
            ghostEntityMap.AddClientNonSpawnedGhosts(nonSpawnedGhosts.AsArray(), netDebug);
            ghostEntityMap.AddClientSpawnedGhosts(spawnedGhosts.AsArray(), netDebug);

#if UNITY_EDITOR
            spawnedGhostCount += spawnedGhosts.Length;
#endif
            spawnedGhosts.Clear();
            var reQueueSpawns = new NativeQueue<DelayedSpawnGhost>(Allocator.Temp);
            while (m_DelayedInterpolatedGhostSpawnQueue.Count > 0 &&
                   !m_DelayedInterpolatedGhostSpawnQueue.Peek().clientSpawnTick.IsNewerThan(interpolationTargetTick))
            {
                var ghost = m_DelayedInterpolatedGhostSpawnQueue.Dequeue();
                if (TrySpawnFromDelayedQueue(ref state, ghost, GhostSpawnBuffer.Type.Interpolated, prefabs, ghostCollectionSingleton, out var entity, out bool wasDeleted))
                {
                    spawnedGhosts.Add(new SpawnedGhostMapping { ghost = new SpawnedGhost { ghostId = ghost.ghostId, spawnTick = ghost.serverSpawnTick }, entity = entity, previousEntity = ghost.oldEntity });
                }
                else
                {
                    if (!wasDeleted)
                        reQueueSpawns.Enqueue(ghost);
                }
            }
            while (reQueueSpawns.Count > 0)
                m_DelayedInterpolatedGhostSpawnQueue.Enqueue(reQueueSpawns.Dequeue());

            while (m_DelayedPredictedGhostSpawnQueue.Count > 0 &&
                   !m_DelayedPredictedGhostSpawnQueue.Peek().clientSpawnTick.IsNewerThan(predictionTargetTick))
            {
                var ghost = m_DelayedPredictedGhostSpawnQueue.Dequeue();
                if (TrySpawnFromDelayedQueue(ref state, ghost, GhostSpawnBuffer.Type.Predicted, prefabs, ghostCollectionSingleton, out var entity, out bool wasDeleted))
                {
                    spawnedGhosts.Add(new SpawnedGhostMapping { ghost = new SpawnedGhost { ghostId = ghost.ghostId, spawnTick = ghost.serverSpawnTick }, entity = entity, previousEntity = ghost.oldEntity });
                }
                else
                {
                    if (!wasDeleted)
                        reQueueSpawns.Enqueue(ghost);
                }
            }
            while (reQueueSpawns.Count > 0)
                m_DelayedPredictedGhostSpawnQueue.Enqueue(reQueueSpawns.Dequeue());

            ghostEntityMap.UpdateClientSpawnedGhosts(spawnedGhosts.AsArray());

            ghostCount.m_GhostCompletionCount[2] = m_InstanceCount.CalculateEntityCountWithoutFiltering();

#if UNITY_EDITOR
            if (SystemAPI.TryGetSingletonRW<GhostSpawnSystemAnalytics>(out var analytics))
            {
                spawnedGhostCount += spawnedGhosts.Length;
                analytics.ValueRW.TotalSpawnCount += spawnedGhostCount;
                analytics.ValueRW.GhostObjectSpawnCount += m_PredictedGhostObjectSpawnCount;
            }
            m_PredictedGhostObjectSpawnCount = 0;
#endif
        }

        void ConfigurePrespawnGhost(ref EntityManager entityManager, Entity entity, in GhostSpawnBuffer ghost)
        {
            if(ghost.PrespawnIndex == -1)
                throw new InvalidOperationException("respawning a pre-spawned ghost requires a valid prespawn index");
            entityManager.AddComponentData(entity, new PreSpawnedGhostIndex {Value = ghost.PrespawnIndex});
            entityManager.AddSharedComponent(entity, new SceneSection
            {
                SceneGUID = ghost.SceneGUID,
                Section = ghost.SectionIndex
            });
        }

        unsafe Entity AddToDelayedSpawnQueue(ref EntityManager entityManager, NativeQueue<DelayedSpawnGhost> delayedSpawnQueue, in GhostSpawnBuffer ghost, ref NativeArray<SnapshotDataBuffer> snapshotDataBuffer, in DynamicBuffer<GhostCollectionPrefabSerializer> ghostTypeCollection)
        {
            var snapshotSize = ghostTypeCollection[ghost.GhostType].SnapshotSize;
            var snapshotHistorySize = ghostTypeCollection[ghost.GhostType].SnapshotHistorySize;
            bool hasBuffers = ghostTypeCollection[ghost.GhostType].NumBuffers > 0;

            var entity = entityManager.CreateEntity();
#if !DOTS_DISABLE_DEBUG_NAMES
            entityManager.SetName(entity, $"GHOST-PLACEHOLDER-{ghost.GhostType}");
#endif
            entityManager.AddComponentData(entity, new GhostInstance { ghostId = ghost.GhostID, ghostType = ghost.GhostType, spawnTick = ghost.ServerSpawnTick });
            entityManager.AddComponent<PendingSpawnPlaceholder>(entity);
            if (PrespawnHelper.IsPrespawnGhostId(ghost.GhostID))
                ConfigurePrespawnGhost(ref entityManager, entity, ghost);

            var newBuffer = entityManager.AddBuffer<SnapshotDataBuffer>(entity);
            newBuffer.ResizeUninitialized(snapshotSize * snapshotHistorySize);
            var snapshotData = (byte*)newBuffer.GetUnsafePtr();
            //Add also the SnapshotDynamicDataBuffer if the entity has buffers to copy the dynamic contents
            if (hasBuffers)
                entityManager.AddBuffer<SnapshotDynamicDataBuffer>(entity);
            entityManager.AddComponentData(entity, new SnapshotData { SnapshotSize = snapshotSize, SnapshotHistorySize = snapshotHistorySize, LatestIndex = 0 });

            delayedSpawnQueue.Enqueue(new GhostSpawnSystem.DelayedSpawnGhost { ghostId = ghost.GhostID, ghostType = ghost.GhostType, clientSpawnTick = ghost.ClientSpawnTick, serverSpawnTick = ghost.ServerSpawnTick, oldEntity = entity, predictedSpawnEntity = ghost.PredictedSpawnEntity });

            UnsafeUtility.MemClear(snapshotData, snapshotSize * snapshotHistorySize);
            UnsafeUtility.MemCpy(snapshotData, (byte*)snapshotDataBuffer.GetUnsafeReadOnlyPtr() + ghost.DataOffset, snapshotSize);
            if (hasBuffers)
            {
                //Resize and copy the associated dynamic buffer snapshot data
                var snapshotDynamicBuffer = entityManager.GetBuffer<SnapshotDynamicDataBuffer>(entity);
                var dynamicDataCapacity = SnapshotDynamicBuffersHelper.CalculateBufferCapacity(ghost.DynamicDataSize, out var _, snapshotHistorySize);
                snapshotDynamicBuffer.ResizeUninitialized((int)dynamicDataCapacity);
                var dynamicSnapshotData = (byte*)snapshotDynamicBuffer.GetUnsafePtr();
                if (dynamicSnapshotData == null)
                    throw new InvalidOperationException("snapshot dynamic data buffer not initialized but ghost has dynamic buffer contents");

                // Update the dynamic data header (uint[snapshotHistorySize]) by writing the used size for the current slot
                // (for new spawned entity is 0). Is un-necessary to initialize all the header slots to 0 since that information is only used
                // for sake of delta compression and, because that depend on the acked tick, only initialized and relevant slots are accessed in general.
                // For more information about the layout, see SnapshotData.cs.
                ((uint*)dynamicSnapshotData)[0] = ghost.DynamicDataSize;
                var headerSize = SnapshotDynamicBuffersHelper.GetHeaderSize(snapshotHistorySize);
                UnsafeUtility.MemCpy(dynamicSnapshotData + headerSize, (byte*)snapshotDataBuffer.GetUnsafeReadOnlyPtr() + ghost.DataOffset + snapshotSize, ghost.DynamicDataSize);
            }

            return entity;
        }

        unsafe bool TrySpawnFromDelayedQueue(ref SystemState state, in DelayedSpawnGhost ghost, GhostSpawnBuffer.Type spawnType, in NativeArray<GhostCollectionPrefab> prefabs, Entity ghostCollectionSingleton, out Entity entity, out bool wasDeleted)
        {
            entity = Entity.Null;
            wasDeleted = false;
            var entityManager = state.EntityManager;

            // This ghost is not ready to be spawned (not loaded yet or was unloaded)
            if (prefabs[ghost.ghostType].GhostPrefab == Entity.Null)
                return false;

            // Entity has been destroyed while it was in the queue
            if (!entityManager.HasComponent<GhostInstance>(ghost.oldEntity))
            {
                wasDeleted = true;
                return false;
            }

            // Spawn actual entity
            entity = SpawnGhost(ref state, ghost.predictedSpawnEntity, ghost.ghostType, prefabs);
            if(entityManager.HasComponent<PredictedGhostSpawnRequest>(entity))
                entityManager.RemoveComponent<PredictedGhostSpawnRequest>(entity);
            if (entityManager.HasComponent<GhostPrefabMetaData>(entity))
            {
                ref var toRemove = ref entityManager.GetComponentData<GhostPrefabMetaData>(entity).Value.Value.DisableOnInterpolatedClient;
                if (spawnType == GhostSpawnBuffer.Type.Predicted)
                    toRemove = ref entityManager.GetComponentData<GhostPrefabMetaData>(entity).Value.Value.DisableOnPredictedClient;
                var linkedEntityGroup = entityManager.GetBuffer<LinkedEntityGroup>(entity).ToNativeArray(Allocator.Temp);
                //Need copy because removing component will invalidate the buffer pointer, since introduce structural changes
                for (int rm = 0; rm < toRemove.Length; ++rm)
                {
                    var compType = ComponentType.ReadWrite(TypeManager.GetTypeIndexFromStableTypeHash(toRemove[rm].StableHash));
                    entityManager.RemoveComponent(linkedEntityGroup[toRemove[rm].EntityIndex].Value, compType);
                }
            }
            entityManager.SetComponentData(entity, entityManager.GetComponentData<SnapshotData>(ghost.oldEntity));
            if (PrespawnHelper.IsPrespawnGhostId(ghost.ghostId))
            {
                entityManager.AddComponentData(entity, entityManager.GetComponentData<PreSpawnedGhostIndex>(ghost.oldEntity));
                entityManager.AddSharedComponent(entity, entityManager.GetSharedComponent<SceneSection>(ghost.oldEntity));
            }
            var ghostComponentData = entityManager.GetComponentData<GhostInstance>(ghost.oldEntity);
            entityManager.SetComponentData(entity, ghostComponentData);
            var oldBuffer = entityManager.GetBuffer<SnapshotDataBuffer>(ghost.oldEntity);
            var newBuffer = entityManager.GetBuffer<SnapshotDataBuffer>(entity);
            newBuffer.ResizeUninitialized(oldBuffer.Length);
            UnsafeUtility.MemCpy(newBuffer.GetUnsafePtr(), oldBuffer.GetUnsafeReadOnlyPtr(), oldBuffer.Length);
            //copy the old buffers content to the new entity.
            //Perf FIXME: if we can introduce a "move" like concept for buffer to transfer ownership we can avoid a lot of copies and
            //allocations
            var ghostTypeCollection = entityManager.GetBuffer<GhostCollectionPrefabSerializer>(ghostCollectionSingleton);
            bool hasBuffers = ghostTypeCollection[ghost.ghostType].NumBuffers > 0;
            if (hasBuffers)
            {
                var oldDynamicBuffer = entityManager.GetBuffer<SnapshotDynamicDataBuffer>(ghost.oldEntity);
                var newDynamicBuffer = entityManager.GetBuffer<SnapshotDynamicDataBuffer>(entity);
                newDynamicBuffer.ResizeUninitialized(oldDynamicBuffer.Length);
                UnsafeUtility.MemCpy(newDynamicBuffer.GetUnsafePtr(), oldDynamicBuffer.GetUnsafeReadOnlyPtr(), oldDynamicBuffer.Length);
            }
            entityManager.DestroyEntity(ghost.oldEntity);

            return true;
        }
    }

    /// <summary>
    /// Since GameObject side of the spawn is deferred to later (so that we can have the right values coming from GhostUpdateSystem while in Awake),
    /// we mark it as pending and SetActive later to control when Awake gets triggered. This way user logic in Awake has non-default GhostField values.
    /// </summary>
    internal struct PendingClientGameObjectSpawn : IComponentData
    {
        public bool ShouldBeActive;
    }

    /// <summary>
    /// In order to get ghost state accessible from GameObject's awake, we need the awake to execute after snapshot data has been deserialized in GhostUpdateSystem
    /// </summary>
    [UpdateInGroup(typeof(GhostSimulationSystemGroup))]
    [UpdateAfter(typeof(GhostUpdateSystem))]
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)] // This isn't on thin clients since GhostUpdateSystem isn't on thin clients either.
    internal partial class GhostGameObjectSpawnSystem : SystemBase
    {
        EntityQuery m_PendingSpawnQuery;

        protected override void OnCreate()
        {
            if (this.World.Unmanaged.IsHost())
            {
                this.Enabled = false;
                return;
            }

            using var builder = new EntityQueryBuilder(Allocator.Temp);
            m_PendingSpawnQuery = this.EntityManager.CreateEntityQuery(builder.WithAll<PendingClientGameObjectSpawn, GhostInstance>());
            RequireForUpdate(m_PendingSpawnQuery);
        }

        protected override void OnUpdate()
        {

            // Design note: we could potentially move the burstable part of this system to the spawn system, with the entities spawn logic. But it'd make potential GO batching a bit harder and it'd also mean you'd get non-initialized GOs present for a few systems before they are initialized later in this system. If there's custom user systems introduced in between, this could be weird.
            using var pendingEntities = m_PendingSpawnQuery.ToEntityArray(Allocator.Temp);
            using var ghostInstances = m_PendingSpawnQuery.ToComponentDataArray<GhostInstance>(Allocator.Temp);
            using var pendingSpawn = m_PendingSpawnQuery.ToComponentDataArray<PendingClientGameObjectSpawn>(Allocator.Temp);
            using NativeList<EntityId> objectsToReenable = new NativeList<EntityId>(pendingEntities.Length, Allocator.Temp);
            var prefabsEntity = SystemAPI.GetSingletonEntity<GhostCollection>();
            var prefabs = EntityManager.GetBuffer<GhostCollectionPrefab>(prefabsEntity).ToNativeArray(Allocator.Temp);
            var links = new NativeArray<GhostEntityMapping.EntityLink>(pendingEntities.Length, Allocator.Temp);
            var allGOs = new NativeArray<EntityId>(pendingEntities.Length, Allocator.Temp);

            using var instances = new NativeArray<EntityId>(1, Allocator.Temp);
            using var transformInstances = new NativeArray<EntityId>(1, Allocator.Temp);
            using var prefabInstancesDisposable = new NativeArray<EntityId>(1, Allocator.Temp);

#if UNITY_EDITOR
            if (SystemAPI.TryGetSingletonRW<GhostSpawnSystemAnalytics>(out var analytics))
            {
                analytics.ValueRW.GhostObjectSpawnCount += pendingEntities.Length;
            }
#endif

            for (int i = 0; i < pendingEntities.Length; i++)
            {
                var spawnedEntity = pendingEntities[i];
                var type = ghostInstances[i].ghostType;
                var prefabEntity = prefabs[type].GhostPrefab;
                var goPrefab = EntityManager.GetComponentData<GhostGameObjectLink>(prefabEntity).AssociatedGameObject;
                var prefabId = prefabInstancesDisposable;
                prefabId[0] = goPrefab;
                // setting the prefab inactive in order to control when the GameObject's awake gets called. This way we can delay it until we've injected it with
                // the appropriate world and entity
                // TODO-release@potentialOptim batch these GameObject calls if we see this system is too heavy weight
                // TODO-release@potentialOptim we can also potentially burst this
                GameObject.SetGameObjectsActive(prefabId, false); // TODO-release@potentialOptim We can potentially apply the setactive only once per prefab (have a bool to mark them as "already disabled" and add them in a list to be reenabled at the end of the system OnUpdate). But the set active is already pretty quick, especially compared to the actual GameObject Instantiate.
                GameObject.InstantiateGameObjects(goPrefab, 1, instances, transformInstances);
                var shouldPrefabBeActive = EntityManager.GetComponentData<PendingClientGameObjectSpawn>(prefabEntity).ShouldBeActive;
                GameObject.SetGameObjectsActive(prefabId, shouldPrefabBeActive);

                var link = new GhostGameObjectLink(instances[0], transformInstances[0]);

                // Inject linked entity and world in GO and do initialization steps.
                // This also executes even if users don't plan to reactivate the GO, to make sure that netcode logic can still run on a valid entity
                // There's a symmetric release in the Despawn system
                var newLink = GhostEntityMapping.AcquireEntityReferenceGameObject(link.AssociatedGameObject, link.AssociatedTransform, goPrefab, forWorld: this.World.Unmanaged, injectedEntity: pendingEntities[i]);
                links[i] = newLink;
                allGOs[i] = instances[0];

                EntityManager.SetComponentData(spawnedEntity, link);

                if (pendingSpawn[i].ShouldBeActive)
                {
                    objectsToReenable.Add(link.AssociatedGameObject);
                }
            }

            // managed
            {
                List<Object> allGOsAsObjects = new();
                Resources.EntityIdsToObjectList(allGOs, allGOsAsObjects);
                for (int i = 0; i < pendingEntities.Length; i++)
                {
                    var ghost = ((GameObject)allGOsAsObjects[i]).GetComponent<GhostObject>();
                    ghost.ClientRuntimeInitialize(links[i]);
                }
            }

            // This needs to execute in this system, since we want state to be accessible in Awake (and so this system needs to execute after GhostUpdateSystem)
            GameObject.SetGameObjectsActive(objectsToReenable.AsArray(), true); // Triggers the Awake

            EntityManager.RemoveComponent<PendingClientGameObjectSpawn>(m_PendingSpawnQuery);
        }

        internal static void TryGetAndValidateWorldForSpawn(out WorldUnmanaged world)
        {
            var worldCandidate = Netcode.Instance.m_ActiveWorld;
            string invalidWorldMessage = $"Invalid world {worldCandidate} for spawn. You can only spawn a ghost on a server or during prediction on a client.";

            if (!worldCandidate.ExistsAndIsCreated())
            {
                // Can't elegantly fail with this, so we just throw
                throw new InvalidOperationException(invalidWorldMessage);
            }
#if DEBUG_NGO_UNIFIED
            // Leaving this here as it is useful to know what world is being assigned to which instance (for sanity checks)
            else
            {
                Debug.Log($"Selected {worldCandidate.Name} for spawning a GhostObject.");
            }
#endif

            world = worldCandidate.Unmanaged;

            if (worldCandidate.IsClient() && worldCandidate.LocalConnection.GetConnectionState() >= ConnectionState.State.Connecting && worldCandidate.NetworkTime.IsInPredictionLoop)
            {
                return;
            }

            if (worldCandidate.IsServer())
            {
                return;
            }

            // We log an error, but keep the spawn flow to continue as usual. The ghost will be cleaned up by systems later, the usual way.
            // We're not throwing or interrupting the spawn here in order to not fight the existing logic for handling bad spawns.
            Debug.LogError(invalidWorldMessage);
        }
    }
}
