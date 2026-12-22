using Unity.Entities;
using Unity.Collections;
using UnityEngine.Scripting.APIUpdating;

namespace Unity.Netcode
{
    internal struct GhostUpdateVersion : IComponentData
    {
        public uint LastSystemVersion;
    }

    /// <summary>
    /// Singleton entity used store the entities references for all the spawned ghost.
    /// </summary>
    [MovedFrom(true, "Unity.NetCode")]
    public struct SpawnedGhostEntityMap : IComponentData
    {
        /// <summary>
        /// Updated by the <see cref="GhostReceiveSystem"/> and the <see cref="GhostSendSystem"/> when a ghost is spawned/despawned,
        /// let you retrieve the spawned ghost entity reference from the ghost <see cref="SpawnedGhost"/> identity.
        /// </summary>
        public NativeParallelHashMap<SpawnedGhost, Entity>.ReadOnly Value;
        internal NativeParallelHashMap<SpawnedGhost, Entity> SpawnedGhostMapRW;

        // Server data
        internal NativeList<int> ServerDestroyedPrespawns;
        internal NativeArray<int> m_ServerAllocatedGhostIds;
        internal NativeQueue<int> m_ServerFreeGhostIds;

        internal void SetServerAllocatedPrespawnGhostId(int prespawnCount)
        {
            m_ServerAllocatedGhostIds[1] = prespawnCount;
        }

        internal static int AllocateServerGhostId(NativeQueue<int> freeGhostIds, NativeArray<int> allocatedGhostIds)
        {
            if (freeGhostIds.TryDequeue(out var ghostId))
                return ghostId;
            ghostId = allocatedGhostIds[0];
            allocatedGhostIds[0] = ghostId + 1;
            return ghostId;
        }

        // Client data
        internal NativeParallelHashMap<int, Entity> ClientGhostEntityMap;
        /// <summary>Placeholders despawned before their promotion, mapped to the promoted entity, so the parked despawn never resolves through the <see cref="SpawnedGhost"/> key that every incarnation of a prespawn shares.</summary>
        internal NativeHashMap<Entity, Entity> ClientPlaceholderToPromotedMap;

        internal void AddClientNonSpawnedGhosts(NativeArray<NonSpawnedGhostMapping> ghosts, NetDebug netDebug)
        {
            for (int i = 0; i < ghosts.Length; ++i)
            {
                var ghostId = ghosts[i].ghostId;
                var ent = ghosts[i].entity;
                if (!ClientGhostEntityMap.TryAdd(ghostId, ent))
                {
                    netDebug.LogError($"Ghost ID {ghostId} has already been added");
                    ClientGhostEntityMap[ghostId] = ent;
                }
            }
        }

        internal void AddClientSpawnedGhosts(NativeArray<SpawnedGhostMapping> ghosts, NetDebug netDebug)
        {
            for (int i = 0; i < ghosts.Length; ++i)
            {
                var ghost = ghosts[i].ghost;
                var ent = ghosts[i].entity;
                if (!ClientGhostEntityMap.TryAdd(ghost.ghostId, ent))
                {
                    netDebug.LogError($"Ghost ID {ghost.ghostId} has already been added");
                    ClientGhostEntityMap[ghost.ghostId] = ent;
                }

                SpawnedGhostMapRW[ghost] = ent;
            }
        }
        internal void UpdateClientSpawnedGhosts(NativeArray<SpawnedGhostMapping> ghosts)
        {
            for (int i = 0; i < ghosts.Length; ++i)
            {
                var ghost = ghosts[i].ghost;
                var ent = ghosts[i].entity;
                var prevEnt = ghosts[i].previousEntity;
                // If the ghost is also in the desapwn queue it will not be in the ghost map
                // If a ghost id previously used for an interpolated ghost is not used for a predicted ghost
                // a different ghost might be in the ghost map
                if (ClientGhostEntityMap.TryGetValue(ghost.ghostId, out var existing) && existing == prevEnt)
                    ClientGhostEntityMap[ghost.ghostId] = ent;
                else
                    ClientPlaceholderToPromotedMap.Add(prevEnt, ent);
                SpawnedGhostMapRW[ghost] = ent;
            }
        }
    }
}
