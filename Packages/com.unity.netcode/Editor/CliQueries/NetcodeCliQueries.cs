using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Entities;
using Unity.Netcode.NetcodeTime;
using UnityEditor;

namespace Unity.Netcode.Editor.Cli
{
    /// <summary>
    /// Read and write operations behind the netcode CLI commands. The commands themselves live in the
    /// Unity.NetCode.Editor.CLI assembly, which only compiles when com.unity.pipeline is installed; keeping the
    /// logic here means the netcode test suite compiles and exercises it without the pipeline.
    /// Errors are thrown as <see cref="InvalidOperationException"/> or <see cref="ArgumentException"/> with
    /// a message that names the next step to take.
    /// </summary>
    static partial class NetcodeCliQueries
    {
        internal const string NoWorldsMessage =
            "No netcode worlds. Enter play mode (editor.playmode start) in a scene that uses ClientServerBootstrap.";

        internal static WorldListResult ListWorlds(string worldType = null)
        {
            var result = new WorldListResult { IsPlaying = EditorApplication.isPlaying };
            foreach (var world in GetNetcodeWorlds(null, requireAny: false, worldType: worldType))
            {
                var em = world.EntityManager;
                var summary = new WorldSummary
                {
                    Name = world.Name,
                    WorldType = GetWorldType(world),
                    SequenceNumber = world.SequenceNumber,
                };
                using (var connections = em.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamConnection>()))
                    summary.ConnectionCount = connections.CalculateEntityCount();
                using (var inGame = em.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamConnection>(), ComponentType.ReadOnly<NetworkStreamInGame>()))
                    summary.InGameConnectionCount = inGame.CalculateEntityCount();
                using (var ghosts = em.CreateEntityQuery(ComponentType.ReadOnly<GhostInstance>()))
                    summary.GhostCount = ghosts.CalculateEntityCount();
                if (TryGetSingleton(em, out NetworkTime time))
                {
                    summary.ServerTick = ToTick(time.ServerTick);
                    summary.InterpolationTick = ToTick(time.InterpolationTick);
                }
                result.Worlds.Add(summary);
            }
            return result;
        }

        internal static ConnectionStateResult GetConnectionState(string worldFilter, string worldType = null)
        {
            var result = new ConnectionStateResult();
            foreach (var world in GetNetcodeWorlds(worldFilter, worldType: worldType))
            {
                var em = world.EntityManager;
                // The driver store is written by jobs; finish them before reading it on the main thread.
                em.CompleteAllTrackedJobs();
                var worldResult = new WorldConnections { World = world.Name, WorldType = GetWorldType(world) };
                var hasDriver = TryGetSingleton(em, out NetworkStreamDriver driver);
                if (hasDriver)
                {
                    try { worldResult.LocalEndpoint = driver.GetLocalEndPoint().ToString(); }
                    catch (Exception) { worldResult.LocalEndpoint = null; }
                }

                using var query = em.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamConnection>());
                using var entities = query.ToEntityArray(Allocator.Temp);
                foreach (var entity in entities)
                {
                    var connection = em.GetComponentData<NetworkStreamConnection>(entity);
                    var summary = new ConnectionSummary
                    {
                        Entity = entity.ToString(),
                        State = connection.CurrentState.ToString(),
                        InGame = em.HasComponent<NetworkStreamInGame>(entity),
                    };
                    if (em.HasComponent<NetworkId>(entity))
                        summary.NetworkId = em.GetComponentData<NetworkId>(entity).Value;
                    if (hasDriver)
                    {
                        // A connection being torn down can have a stale transport handle; report it on this
                        // connection rather than failing the whole call.
                        try
                        {
                            summary.TransportState = driver.GetConnectionState(connection).ToString();
                            summary.RemoteEndpoint = driver.GetRemoteEndPoint(connection).ToString();
                            summary.UsesRelay = driver.UseRelay(connection);
                        }
                        catch (Exception e)
                        {
                            summary.TransportError = e.Message;
                        }
                    }
                    if (em.HasComponent<NetworkSnapshotAck>(entity))
                    {
                        var ack = em.GetComponentData<NetworkSnapshotAck>(entity);
                        summary.EstimatedRttMs = ack.EstimatedRTT;
                        summary.RttDeviationMs = ack.DeviationRTT;
                        summary.ServerCommandAge = ack.ServerCommandAge;
                        if (world.IsClient())
                            summary.SnapshotPacketLossPercent = ack.SnapshotPacketLoss.CombinedPacketLossPercent * 100.0;
                    }
                    worldResult.Connections.Add(summary);
                }
                result.Worlds.Add(worldResult);
            }
            return result;
        }

        internal static GhostListResult ListRuntimeGhostTypes(string worldFilter, string worldType = null)
        {
            var result = new GhostListResult { Source = "runtime", Worlds = new List<WorldGhostTypes>() };
            foreach (var world in GetNetcodeWorlds(worldFilter, worldType: worldType))
            {
                if (world.IsThinClient())
                    continue;
                var em = world.EntityManager;
                var worldResult = new WorldGhostTypes { World = world.Name, WorldType = GetWorldType(world) };
                result.Worlds.Add(worldResult);
                if (!TryGetGhostCollectionPrefabs(em, out var prefabs))
                    continue;

                var instanceCounts = CountGhostInstancesByType(em);
                for (var i = 0; i < prefabs.Length; i++)
                {
                    var prefab = prefabs[i];
                    var ghostTypeGuid = ((Hash128)prefab.GhostType).ToString();
                    var loaded = prefab.GhostPrefab != Entity.Null;
                    var summary = new GhostTypeSummary
                    {
                        GhostType = ghostTypeGuid,
                        PrefabPath = NullIfEmpty(AssetDatabase.GUIDToAssetPath(ghostTypeGuid)),
                        Loaded = loaded,
                        InstanceCount = instanceCounts.TryGetValue(i, out var count) ? count : 0,
                    };
                    if (TryGetGhostMetaData(em, prefab.GhostPrefab, out var blob))
                    {
                        ref var meta = ref blob.Value;
                        summary.Name = meta.Name.ToString();
                        summary.DefaultMode = BlobDefaultModeName(meta.DefaultMode);
                        summary.SupportedModes = BlobSupportedModesName(meta.SupportedModes);
                        summary.Importance = meta.Importance;
                    }
                    worldResult.GhostTypes.Add(summary);
                }
            }
            return result;
        }

        // ---- Shared helpers ----

        /// <summary>
        /// Netcode worlds (client, thin client, server) currently alive, filtered by a case-insensitive substring of
        /// the world name. Walks <see cref="World.All"/> rather than <see cref="ClientServerBootstrap"/>'s lists so
        /// worlds created by custom bootstraps and test fixtures are included.
        /// </summary>
        internal static List<World> GetNetcodeWorlds(string worldFilter, bool requireAny = true, string worldType = null)
        {
            var worldTypeFilter = ParseWorldType(worldType);
            var worlds = new List<World>();
            foreach (var world in World.All)
            {
                if (!world.IsCreated || !world.IsNetcode())
                    continue;
                if (!string.IsNullOrEmpty(worldFilter) && world.Name.IndexOf(worldFilter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (worldTypeFilter != null && !MatchesWorldType(world, worldTypeFilter))
                    continue;
                worlds.Add(world);
            }

            if (requireAny && worlds.Count == 0)
            {
                if (string.IsNullOrEmpty(worldFilter) && worldTypeFilter == null)
                    throw new InvalidOperationException(NoWorldsMessage);
                var criteria = string.Join(" and ", new[]
                {
                    string.IsNullOrEmpty(worldFilter) ? null : $"a name containing '{worldFilter}'",
                    worldTypeFilter == null ? null : $"world type {worldTypeFilter}",
                }.Where(c => c != null));
                throw new ArgumentException($"No netcode world has {criteria}. Run netcode list_worlds for the worlds and their types.");
            }
            return worlds;
        }

        internal const string WorldTypeArgumentDescription = "Only worlds of this netcode world type: server (servers and hosts), client (clients and hosts), host or thin_client.";

        static readonly string[] k_WorldTypes = { "server", "client", "host", "thin_client" };

        static string ParseWorldType(string worldType)
        {
            if (string.IsNullOrWhiteSpace(worldType))
                return null;
            var normalized = worldType.Trim().ToLowerInvariant().Replace('-', '_').Replace(" ", "_");
            if (normalized == "thinclient")
                normalized = "thin_client";
            if (!k_WorldTypes.Contains(normalized))
                throw new ArgumentException($"world_type must be one of {string.Join(", ", k_WorldTypes)}; got '{worldType}'.");
            return normalized;
        }

        // A host world runs both a server and a client, so it answers to both types.
        static bool MatchesWorldType(World world, string worldType) => worldType switch
        {
            "server" => world.IsServer(),
            "client" => world.IsClient() && !world.IsThinClient(),
            "host" => world.IsHost(),
            "thin_client" => world.IsThinClient(),
            _ => false,
        };

        internal static string GetWorldType(World world)
        {
            if (world.IsThinClient())
                return "thin_client";
            if (world.IsHost())
                return "host";
            return world.IsServer() ? "server" : "client";
        }

        /// <summary>
        /// Arguments bind numbers to enums without checking them, so `--mode 3` would otherwise arrive as an
        /// undefined value and be written as-is.
        /// </summary>
        internal static void RequireDefined<T>(T value, string argumentName) where T : struct, Enum
        {
            if (!Enum.IsDefined(typeof(T), value))
                throw new ArgumentException($"{argumentName} must be one of {string.Join(", ", Enum.GetNames(typeof(T)))}; got '{value}'.");
        }

        internal static uint? ToTick(NetworkTick tick) => tick.IsValid ? tick.TickIndexForValidTick : null;

        internal static bool TryGetSingleton<T>(EntityManager em, out T value) where T : unmanaged, IComponentData
        {
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<T>());
            return query.TryGetSingleton(out value);
        }

        static Dictionary<int, int> CountGhostInstancesByType(EntityManager em)
        {
            var counts = new Dictionary<int, int>();
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<GhostInstance>());
            using var instances = query.ToComponentDataArray<GhostInstance>(Allocator.Temp);
            foreach (var instance in instances)
            {
                counts.TryGetValue(instance.ghostType, out var count);
                counts[instance.ghostType] = count + 1;
            }
            return counts;
        }

        static Dictionary<int, string> GetGhostTypeNamesByIndex(EntityManager em)
        {
            var names = new Dictionary<int, string>();
            if (!TryGetGhostCollectionPrefabs(em, out var prefabs))
                return names;
            for (var i = 0; i < prefabs.Length; i++)
            {
                if (TryGetGhostMetaData(em, prefabs[i].GhostPrefab, out var blob))
                    names[i] = blob.Value.Name.ToString();
            }
            return names;
        }

        // The ghost collection's prefab list; a GhostInstance.ghostType is an index into it.
        static bool TryGetGhostCollectionPrefabs(EntityManager em, out DynamicBuffer<GhostCollectionPrefab> prefabs)
        {
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<GhostCollection>());
            if (!query.TryGetSingletonEntity<GhostCollection>(out var collectionEntity))
            {
                prefabs = default;
                return false;
            }
            prefabs = em.GetBuffer<GhostCollectionPrefab>(collectionEntity, true);
            return true;
        }

        // Metadata of a loaded ghost prefab entity; false while the prefab is still loading.
        static bool TryGetGhostMetaData(EntityManager em, Entity prefab, out BlobAssetReference<GhostPrefabBlobMetaData> blob)
        {
            if (prefab == Entity.Null || !em.HasComponent<GhostPrefabMetaData>(prefab))
            {
                blob = default;
                return false;
            }
            blob = em.GetComponentData<GhostPrefabMetaData>(prefab).Value;
            return true;
        }

        static string BlobDefaultModeName(GhostPrefabBlobMetaData.GhostMode mode) => mode switch
        {
            GhostPrefabBlobMetaData.GhostMode.Interpolated => nameof(GhostMode.Interpolated),
            GhostPrefabBlobMetaData.GhostMode.Predicted => nameof(GhostMode.Predicted),
            GhostPrefabBlobMetaData.GhostMode.Both => nameof(GhostMode.OwnerPredicted),
            _ => mode.ToString(),
        };

        static string BlobSupportedModesName(GhostPrefabBlobMetaData.GhostMode mode) => mode switch
        {
            GhostPrefabBlobMetaData.GhostMode.Interpolated => nameof(GhostModeMask.Interpolated),
            GhostPrefabBlobMetaData.GhostMode.Predicted => nameof(GhostModeMask.Predicted),
            GhostPrefabBlobMetaData.GhostMode.Both => nameof(GhostModeMask.All),
            _ => mode.ToString(),
        };

        static string NullIfEmpty(string value) => string.IsNullOrEmpty(value) ? null : value;
    }
}
