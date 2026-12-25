using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Entities;
using Unity.Networking.Transport;
using UnityEditor;

namespace Unity.Netcode.Editor.Cli
{
    static partial class NetcodeCliQueries
    {
        // ---- Disconnect, kick, reconnect ----

        /// <summary>
        /// Disconnects client worlds from their server by requesting a disconnect on their connection, the same as
        /// game code would. Thin clients are included only when <paramref name="worldFilter"/> or the world type selects them.
        /// </summary>
        internal static SessionActionResult Disconnect(string worldFilter, string worldType = null)
        {
            var result = new SessionActionResult { Action = "disconnect" };
            var worlds = GetClientWorldsToDisconnect(worldFilter, worldType);
            if (worlds.Count == 0)
                throw new InvalidOperationException("No client world to disconnect. A single world host has no client connection of its own; stop the host instead (editor.playmode stop).");

            foreach (var world in worlds)
            {
                var em = world.EntityManager;
                using var query = em.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamConnection>());
                using var connections = query.ToEntityArray(Allocator.Temp);
                if (connections.Length == 0)
                {
                    result.Skipped[world.Name] = "Not connected.";
                    continue;
                }
                foreach (var connection in connections)
                    RequestDisconnect(em, connection);
                result.AppliedTo.Add(world.Name);
            }
            if (result.AppliedTo.Count > 0)
                result.Notes.Add("The connections close on the next tick. Connect again with netcode.session reconnect.");
            return result;
        }

        /// <summary>Disconnects the client with <paramref name="networkId"/> from the server world.</summary>
        internal static SessionActionResult Kick(int networkId, string worldFilter)
        {
            var servers = GetNetcodeWorlds(worldFilter, worldType: "server");
            var result = new SessionActionResult { Action = "kick" };
            foreach (var world in servers)
            {
                var em = world.EntityManager;
                using var query = em.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamConnection>(), ComponentType.ReadOnly<NetworkId>());
                using var entities = query.ToEntityArray(Allocator.Temp);
                using var ids = query.ToComponentDataArray<NetworkId>(Allocator.Temp);
                for (var i = 0; i < entities.Length; i++)
                {
                    if (ids[i].Value != networkId)
                        continue;
                    RequestDisconnect(em, entities[i]);
                    result.AppliedTo.Add(world.Name);
                    result.Notes.Add($"Connection {networkId} closes on the next server tick; the client sees a {nameof(NetworkStreamDisconnectReason.ClosedByRemote)} disconnect.");
                    return result;
                }
            }

            var known = servers.SelectMany(ConnectedNetworkIds).Distinct().OrderBy(id => id).ToList();
            throw new ArgumentException(known.Count == 0
                ? $"No client is connected to {string.Join(", ", servers.Select(w => w.Name))}."
                : $"No connection with network id {networkId}. Connected: {string.Join(", ", known)} (netcode get_connection_state --world_type server).");
        }

        // Without a world filter or world type, thin clients are left connected: they are load, not the client under test.
        static List<World> GetClientWorldsToDisconnect(string worldFilter, string worldType)
        {
            if (worldType == null && string.IsNullOrEmpty(worldFilter))
                worldType = "client";
            return GetNetcodeWorlds(worldFilter, worldType: worldType)
                .Where(w => w.IsClient() && !w.IsServer())
                .ToList();
        }

        static void RequestDisconnect(EntityManager em, Entity connection)
        {
            if (!em.HasComponent<NetworkStreamRequestDisconnect>(connection))
                em.AddComponentData(connection, new NetworkStreamRequestDisconnect { Reason = NetworkStreamDisconnectReason.ConnectionClose });
        }

        static IEnumerable<int> ConnectedNetworkIds(World world)
        {
            using var query = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamConnection>(), ComponentType.ReadOnly<NetworkId>());
            using var ids = query.ToComponentDataArray<NetworkId>(Allocator.Temp);
            return ids.Select(id => id.Value).ToList();
        }

        /// <summary>
        /// Disconnects a client world and connects it again to the endpoint it last connected to, then waits until it is
        /// ready (connected, and in game unless <paramref name="requireInGame"/> is false).
        /// </summary>
        internal static async Task<WaitReadyResult> ReconnectAsync(string worldFilter, bool requireInGame, float timeoutSeconds)
        {
            ValidateWaitTimeout(timeoutSeconds);
            if (!EditorApplication.isPlaying)
                throw new InvalidOperationException("Reconnecting needs the worlds to tick. Enter play mode first (editor.playmode start).");

            var clients = GetClientWorldsToDisconnect(worldFilter, null);
            if (clients.Count == 0)
                throw new InvalidOperationException("No client world to reconnect. A single world host has no client connection of its own.");

            var endpoints = new Dictionary<World, NetworkEndpoint>();
            foreach (var world in clients)
            {
                if (!TryGetSingleton(world.EntityManager, out NetworkStreamDriver driver) || !driver.LastEndPoint.IsValid)
                    throw new InvalidOperationException($"{world.Name} has never connected, so there is no endpoint to reconnect to.");
                endpoints[world] = driver.LastEndPoint;
            }

            var started = EditorApplication.timeSinceStartup;
            Disconnect(worldFilter);
            var disconnected = await WaitUntilAsync(() => clients.All(w => !w.IsCreated || CountConnections(w) == 0), timeoutSeconds);
            if (!disconnected)
                throw new TimeoutException("The clients didn't finish disconnecting in time.");

            foreach (var (world, endpoint) in endpoints)
            {
                if (!world.IsCreated)
                    continue;
                var request = world.EntityManager.CreateEntity(typeof(NetworkStreamRequestConnect));
                world.EntityManager.SetComponentData(request, new NetworkStreamRequestConnect { Endpoint = endpoint });
            }

            var remaining = Math.Max(0.1f, timeoutSeconds - (float)(EditorApplication.timeSinceStartup - started));
            var ready = await WaitReadyAsync(() => clients.Where(w => w.IsCreated).ToList(), "The reconnected worlds are gone.", 0, requireInGame, remaining);
            ready.WaitedSeconds = Math.Round(EditorApplication.timeSinceStartup - started, 3);
            return ready;
        }

        static int CountConnections(World world)
        {
            using var query = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamConnection>());
            return query.CalculateEntityCount();
        }

        // ---- Readiness ----

        /// <summary>
        /// Waits until <see cref="GetReadiness"/> reports every selected world ready, or the timeout passes. Worlds that
        /// don't exist yet (just after entering play mode) are waited for too.
        /// </summary>
        internal static async Task<WaitReadyResult> WaitReadyAsync(string worldFilter, string worldType, int minClients, bool requireInGame, float timeoutSeconds)
        {
            ValidateWaitTimeout(timeoutSeconds);
            if (minClients < 0)
                throw new ArgumentException("min_clients must be 0 or more.");
            ParseWorldType(worldType);
            if (!EditorApplication.isPlaying)
                throw new InvalidOperationException("Waiting needs the worlds to tick. Enter play mode first (editor.playmode start).");

            return await WaitReadyAsync(() => GetNetcodeWorlds(worldFilter, requireAny: false, worldType: worldType), NoMatchingWorldsReason(worldFilter, worldType), minClients, requireInGame, timeoutSeconds);
        }

        // Worlds are selected again on every poll, so worlds play mode hasn't created yet are waited for too.
        static async Task<WaitReadyResult> WaitReadyAsync(Func<List<World>> selectWorlds, string noWorldsReason, int minClients, bool requireInGame, float timeoutSeconds)
        {
            var started = EditorApplication.timeSinceStartup;
            var ready = await WaitUntilAsync(() => GetReadiness(selectWorlds(), noWorldsReason, minClients, requireInGame).Ready, timeoutSeconds);
            var readiness = GetReadiness(selectWorlds(), noWorldsReason, minClients, requireInGame);
            return new WaitReadyResult
            {
                Ready = readiness.Ready,
                TimedOut = !ready && !readiness.Ready && EditorApplication.isPlaying,
                WaitedSeconds = Math.Round(EditorApplication.timeSinceStartup - started, 3),
                Worlds = readiness.Worlds,
                Reason = readiness.Ready ? null : !EditorApplication.isPlaying ? "Play mode stopped." : readiness.Reason,
            };
        }

        /// <summary>
        /// Whether the selected worlds are ready: each client connected (and in game when
        /// <paramref name="requireInGame"/>), each server or host with at least <paramref name="minClients"/> such
        /// connections. Reports the ghost replication counts on clients alongside.
        /// </summary>
        internal static ReadinessResult GetReadiness(string worldFilter, string worldType, int minClients, bool requireInGame)
            => GetReadiness(GetNetcodeWorlds(worldFilter, requireAny: false, worldType: worldType), NoMatchingWorldsReason(worldFilter, worldType), minClients, requireInGame);

        static string NoMatchingWorldsReason(string worldFilter, string worldType)
            => string.IsNullOrEmpty(worldFilter) && string.IsNullOrEmpty(worldType) ? "No netcode worlds yet." : "No netcode world matches the filter yet.";

        static ReadinessResult GetReadiness(List<World> worlds, string noWorldsReason, int minClients, bool requireInGame)
        {
            var result = new ReadinessResult();
            if (worlds.Count == 0)
            {
                result.Reason = noWorldsReason;
                return result;
            }

            foreach (var world in worlds)
            {
                var em = world.EntityManager;
                var state = new WorldReadiness { World = world.Name, WorldType = GetWorldType(world) };
                using (var connected = em.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamConnection>(), ComponentType.ReadOnly<NetworkId>()))
                    state.Connected = connected.CalculateEntityCount();
                using (var inGame = em.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamConnection>(), ComponentType.ReadOnly<NetworkId>(), ComponentType.ReadOnly<NetworkStreamInGame>()))
                    state.InGame = inGame.CalculateEntityCount();
                var counted = requireInGame ? state.InGame : state.Connected;

                if (world.IsServer())
                {
                    state.Ready = counted >= minClients;
                    if (!state.Ready)
                        state.Reason = $"{counted} of {minClients} client(s) {(requireInGame ? "in game" : "connected")}.";
                }
                else
                {
                    state.Ready = counted > 0;
                    if (!state.Ready)
                        state.Reason = state.Connected == 0 ? "Not connected yet." : "Connected but not in game. Game code adds NetworkStreamInGame; pass require_in_game false if this game doesn't.";
                    if (TryGetSingleton(em, out GhostCount ghosts) && ghosts.IsCreated)
                    {
                        state.GhostsOnServer = ghosts.GhostCountOnServer;
                        state.GhostsReceived = ghosts.GhostCountReceivedOnClient;
                        state.GhostsInstantiated = ghosts.GhostCountInstantiatedOnClient;
                    }
                }
                result.Worlds.Add(state);
            }

            result.Ready = result.Worlds.All(w => w.Ready);
            if (!result.Ready)
                result.Reason = string.Join(" ", result.Worlds.Where(w => !w.Ready).Select(w => $"{w.World}: {w.Reason}"));
            return result;
        }

        static void ValidateWaitTimeout(float timeoutSeconds)
        {
            if (!(timeoutSeconds > 0 && timeoutSeconds <= 600))
                throw new ArgumentException("timeout must be more than 0 and at most 600 seconds.");
        }
    }
}
