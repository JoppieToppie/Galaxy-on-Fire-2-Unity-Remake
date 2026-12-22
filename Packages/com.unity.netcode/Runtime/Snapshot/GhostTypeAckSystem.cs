#if UNITY_EDITOR && !NETCODE_NDEBUG
#define NETCODE_DEBUG
#endif
using System.Diagnostics;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace Unity.Netcode
{
    /// <summary>
    /// Manage the ghost type acks/de-acks sent by client (via <see cref="GhostTypeStreamingRequest"/> rpcs) so the
    /// server knows which ghost types are safe to include in the ghost snapshots on a per-connection basis.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(GhostSimulationSystemGroup))]
    [UpdateAfter(typeof(GhostCollectionSystem))]
    [BurstCompile]
    internal partial struct ServerGhostTypeAckSystem : ISystem
    {
        BufferLookup<GhostTypeAck> m_GhostTypeAckFromEntity;
        ComponentLookup<NetworkId> m_NetworkIdLookup;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            m_GhostTypeAckFromEntity = state.GetBufferLookup<GhostTypeAck>();
            m_NetworkIdLookup = state.GetComponentLookup<NetworkId>(true);
            var builder = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<ReceiveRpcCommandRequest, GhostTypeStreamingRequest>();
            state.RequireForUpdate(state.GetEntityQuery(builder));
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            m_GhostTypeAckFromEntity.Update(ref state);
            m_NetworkIdLookup.Update(ref state);
            var ecb = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>().CreateCommandBuffer(state.WorldUnmanaged);
            var netDebug = SystemAPI.GetSingleton<NetDebug>();
            var job = new GhostTypeStreamingRequestJob
            {
                ghostTypeAckFromEntity = m_GhostTypeAckFromEntity,
                networkIdLookup = m_NetworkIdLookup,
                ecb = ecb,
                netDebug = netDebug
            };
            state.Dependency = job.Schedule(state.Dependency);
        }

        [BurstCompile]
        partial struct GhostTypeStreamingRequestJob : IJobEntity
        {
            public BufferLookup<GhostTypeAck> ghostTypeAckFromEntity;
            [ReadOnly] public ComponentLookup<NetworkId> networkIdLookup;
            public EntityCommandBuffer ecb;
            public NetDebug netDebug;
            public void Execute(Entity entity, in GhostTypeStreamingRequest request, in ReceiveRpcCommandRequest requestComponent)
            {
                var ghostType = request.GetGhostType();
                if (ghostTypeAckFromEntity.TryGetBuffer(requestComponent.SourceConnection, out var ghostTypeAcks))
                {
                    var ackIdx = ghostTypeAcks.IndexOf(ghostType);
                    if (request.Loaded && ackIdx == -1)
                    {
                        LogStartStreaming(netDebug, networkIdLookup[requestComponent.SourceConnection].Value, ghostType);
                        ghostTypeAcks.Add(new GhostTypeAck { GhostType = ghostType });
                    }
                    else if (!request.Loaded && ackIdx != -1)
                    {
                        LogStopStreaming(netDebug, networkIdLookup[requestComponent.SourceConnection].Value, ghostType);
                        ghostTypeAcks.RemoveAtSwapBack(ackIdx);
                    }
                }
                ecb.DestroyEntity(entity);
            }
        }

        [Conditional("NETCODE_DEBUG")]
        private static void LogStartStreaming(in NetDebug netDebug, int connection, in GhostType ghostType)
        {
            netDebug.DebugLog(FixedString.Format("Connection {0} start streaming ghost type {1}", connection, ghostType.ToFixedString()));
        }
        [Conditional("NETCODE_DEBUG")]
        private static void LogStopStreaming(in NetDebug netDebug, int connection, in GhostType ghostType)
        {
            netDebug.DebugLog(FixedString.Format("Connection {0} stop streaming ghost type {1}", connection, ghostType.ToFixedString()));
        }
    }
}
