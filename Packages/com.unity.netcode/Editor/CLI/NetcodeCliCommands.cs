using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Pipeline.Commands;

namespace Unity.Netcode.Editor.Cli
{
    // Netcode for Entities commands for the Unity CLI (com.unity.pipeline), run as `unity command <group> <name>`.
    // Each is a thin wrapper over NetcodeCliQueries, which holds the logic and its tests. The command name is the
    // method name in snake_case, so renaming a method renames its command. Parameter order and Required are wire
    // API too: add new parameters at the end, as optional.

    /// <summary>Worlds, connections, ghost prefabs and the project audit: group <c>netcode</c>.</summary>
    static class NetcodeCliCommands
    {
        const string Group = "netcode";
        internal const string Tag = "networking/netcode";

        [CliGroupCommand(Group, "List the netcode worlds (server, client, thin client, host) with their connections, ghost counts and current ticks. Empty outside play mode.", Tags = new[] { Tag })]
        static object ListWorlds(
            [CliArg("world_type", NetcodeCliQueries.WorldTypeArgumentDescription)] string worldType = null)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.ListWorlds(worldType));

        [CliGroupCommand(Group, "Connections per netcode world: handshake and transport state, network id, endpoints, in-game flag, RTT and snapshot packet loss. Requires play mode.", Tags = new[] { Tag })]
        static object GetConnectionState(
            [CliArg("world", "Only worlds whose name contains this text. Omit for all.")] string world = null,
            [CliArg("world_type", NetcodeCliQueries.WorldTypeArgumentDescription)] string worldType = null)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.GetConnectionState(world, worldType));

        [CliGroupCommand(Group, "List ghost types. In play mode: the ghost collection of each world with instance counts. Otherwise: ghost prefabs in the project.", Tags = new[] { Tag })]
        static object ListGhosts(
            [CliArg("source", "auto (runtime in play mode, else assets), runtime or assets.")] string source = "auto",
            [CliArg("world", "Runtime only: worlds whose name contains this text.")] string world = null,
            [CliArg("folder", "Assets only: search this folder, e.g. Assets/Prefabs.")] string folder = null,
            [CliArg("name_contains", "Assets only: prefab names containing this text.")] string nameContains = null,
            [CliArg("limit", "Assets only: maximum prefabs returned.")] int limit = 200,
            [CliArg("world_type", "Runtime only: " + NetcodeCliQueries.WorldTypeArgumentDescription)] string worldType = null)
        {
            var useRuntime = source?.ToLowerInvariant() switch
            {
                "runtime" => true,
                "assets" => false,
                "auto" or null or "" => NetcodeCliQueries.GetNetcodeWorlds(null, requireAny: false).Count > 0,
                _ => throw new ArgumentException("source must be auto, runtime or assets."),
            };
            return NetcodeCliOutput.ToWire(useRuntime
                ? NetcodeCliQueries.ListRuntimeGhostTypes(world, worldType)
                : NetcodeCliQueries.ListGhostPrefabs(folder, nameContains, limit));
        }

        [CliGroupCommand(Group, "A ghost prefab's authoring settings (GhostAuthoringComponent or GhostObject) as snake_case fields netcode set_ghost_config takes, and, by baking it, its replicated components with GhostField quantization and smoothing, and the components whose serialization variant can be chosen.", Tags = new[] { Tag })]
        static object GetGhostConfig(
            [CliArg("ghost", "Prefab path, prefab GUID (the ghost type) or prefab name.", Required = true)] string ghost,
            [CliArg("include_components", "Bake the prefab to list replicated components, fields and variants. Slower on large prefabs.")] bool includeComponents = true)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.GetGhostConfig(ghost, includeComponents));

        [CliGroupCommand(Group, "Set one ghost prefab setting by its field from netcode get_ghost_config: default_ghost_mode (Interpolated, Predicted, OwnerPredicted), supported_ghost_modes, optimization_mode, importance, max_send_rate, has_owner and the rest. Refuses combinations baking rejects. Saves the prefab; undoable. Not allowed in play mode.", Tags = new[] { Tag })]
        static object SetGhostConfig(
            [CliArg("ghost", "Prefab path, prefab GUID (the ghost type) or prefab name.", Required = true)] string ghost,
            [CliArg("field", "Field name from netcode get_ghost_config, e.g. default_ghost_mode.", Required = true)] string field,
            [CliArg("value", "New value: a number, true or false, or an enum name.", Required = true)] string value,
            [CliArg("dry_run", "Validate and report the change without saving it.")] bool dryRun = false)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.SetGhostConfig(ghost, field, value, dryRun));

        [CliGroupCommand(Group, "Choose how one component of a ghost prefab is serialized, by variant name from netcode get_ghost_config (e.g. LocalTransform as Transform - 2D, or DontSerializeVariant to stop replicating it), like the ghost inspector's variant dropdown. default removes the override. Saves the prefab; undoable. Not allowed in play mode.", Tags = new[] { Tag })]
        static object SetGhostVariant(
            [CliArg("ghost", "Prefab path, prefab GUID (the ghost type) or prefab name.", Required = true)] string ghost,
            [CliArg("component", "Component type name, e.g. LocalTransform.", Required = true)] string component,
            [CliArg("variant", "Variant name from netcode get_ghost_config, or default.", Required = true)] string variant,
            [CliArg("game_object", "Child GameObject holding the component, by name or path from the prefab root. Omit for the root.")] string gameObject = null,
            [CliArg("dry_run", "Validate and report the change without saving it.")] bool dryRun = false)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.SetGhostVariant(ghost, component, variant, gameObject, dryRun));

        [CliGroupCommand(Group, "Check the project as the netcode inspectors do: the global NetcodeConfig (tick rate rules netcode enforces at runtime, debug settings left on, transport timeouts that work against each other, automatic bootstrap) and every ghost prefab (authoring on the root only, owner predicted ghosts with an owner, a default mode the supported modes allow, a MaxSendRate the interpolation window absorbs, GhostObject prefabs hosted with binary worlds).", Tags = new[] { Tag })]
        static object Audit(
            [CliArg("scope", "all, config or ghosts.")] string scope = "all",
            [CliArg("folder", "Ghosts only: prefabs under this folder, e.g. Assets/Prefabs.")] string folder = null,
            [CliArg("limit", "Maximum issues returned (the counts include all).")] int limit = 200)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.Audit(scope, folder, limit));

        /// <summary>
        /// How long a command may wait: the pipeline passes the time left of the request as the double timeout, so stop
        /// a little before it for the reply to land first.
        /// </summary>
        internal static float WaitSeconds(double timeoutInSeconds)
        {
            if (double.IsPositiveInfinity(timeoutInSeconds) || timeoutInSeconds > 600)
                return 600;
            // Leaves a timeout of 0 or less as it is, for the query to reject.
            var margin = Math.Min(2.0, timeoutInSeconds / 10);
            return (float)(timeoutInSeconds - margin);
        }
    }

    /// <summary>PlayMode Tools settings used when play mode creates the netcode worlds: group <c>netcode.playmode</c>.</summary>
    static class NetcodePlayModeCliCommands
    {
        const string Group = "netcode.playmode";

        [CliGroupCommand(Group, "The PlayMode Tools settings: play mode type, thin client count and whether Multiplayer Roles drives the play type. The network simulator is under netcode.simulator.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object GetSettings()
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.GetPlayModeSettings());

        [CliGroupCommand(Group, "Set the PlayMode Tools settings: which worlds play mode creates (ClientAndServer, Client or Server) and how many thin client worlds it adds for load testing. Omitted settings stay as they are. Applies on the next play mode entry.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Set(
            [CliArg("type", "ClientAndServer, Client or Server. Omit to leave unchanged.")] ClientServerBootstrap.PlayType? type = null,
            [CliArg("thin_client_count", "Number of thin clients, 0 for none. Omit to leave unchanged.")] int? thinClientCount = null)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.SetPlayModeSettings(type, thinClientCount));
    }

    /// <summary>Connecting, disconnecting and waiting for clients in play mode: group <c>netcode.session</c>.</summary>
    static class NetcodeSessionCliCommands
    {
        const string Group = "netcode.session";

        [CliGroupCommand(Group, "Disconnect client worlds from their server, as game code would. Tests disconnect handling. Requires play mode.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Disconnect(
            [CliArg("world", "Only client worlds whose name contains this text. Thin clients are left connected unless it names them.")] string world = null)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.Disconnect(world));

        [CliGroupCommand(Group, "Disconnect client worlds and connect them again to the endpoint they last used, then wait until they're connected and in game. Tests reconnection handling. Requires play mode.", Tags = new[] { NetcodeCliCommands.Tag })]
        static async Task<object> Reconnect(
            [CliArg("world", "Only client worlds whose name contains this text.")] string world = null,
            [CliArg("require_in_game", "Wait for NetworkStreamInGame too, which game code adds. False waits for the connection only.")] bool requireInGame = true,
            [CliArg("timeout", "Seconds to wait for the reconnection.")] double timeoutInSeconds = 30)
        {
            var result = await NetcodeCliQueries.ReconnectAsync(world, requireInGame, NetcodeCliCommands.WaitSeconds(timeoutInSeconds));
            return NetcodeCliOutput.ToWire(result);
        }

        [CliGroupCommand(Group, "Disconnect one client from the server by its network id (from netcode get_connection_state). Requires play mode.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Kick(
            [CliArg("network_id", "The client's network id.", Required = true)] int networkId,
            [CliArg("world", "Server world name, when there are several.")] string world = null)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.Kick(networkId, world));

        [CliGroupCommand(Group, "Wait until the netcode worlds are ready: clients connected and in game, servers with at least min_clients of them. Reports ghost replication progress. Use after editor.playmode start. Returns ready false with the reason on timeout.", Tags = new[] { NetcodeCliCommands.Tag })]
        static async Task<object> WaitReady(
            [CliArg("min_clients", "Servers and hosts: clients to wait for.")] int minClients = 0,
            [CliArg("require_in_game", "Count only connections with NetworkStreamInGame, which game code adds. False counts every connection.")] bool requireInGame = true,
            [CliArg("world", "Only worlds whose name contains this text.")] string world = null,
            [CliArg("world_type", NetcodeCliQueries.WorldTypeArgumentDescription)] string worldType = null,
            [CliArg("timeout", "Seconds to wait.")] double timeoutInSeconds = 30)
        {
            var result = await NetcodeCliQueries.WaitReadyAsync(world, worldType, minClients, requireInGame, NetcodeCliCommands.WaitSeconds(timeoutInSeconds));
            return NetcodeCliOutput.ToWire(result);
        }
    }

    /// <summary>Ghost instances in the running worlds: group <c>netcode.ghost</c>.</summary>
    static class NetcodeGhostCliCommands
    {
        const string Group = "netcode.ghost";

        [CliGroupCommand(Group, "Ghost instances in each world: ghost id, type, spawn tick, owner, and on clients whether it's predicted, with the prediction ticks of predicted ghosts. Use the ids with netcode.ghost get and diff. Requires play mode.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object List(
            [CliArg("world", "Only worlds whose name contains this text.")] string world = null,
            [CliArg("world_type", NetcodeCliQueries.WorldTypeArgumentDescription)] string worldType = null,
            [CliArg("type_contains", "Only ghost types whose name contains this text.")] string typeContains = null,
            [CliArg("limit", "Maximum ghosts returned per world.")] int limit = 100,
            [CliArg("predicted_only", "Only client worlds, and only the ghosts they predict.")] bool predictedOnly = false)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.ListGhostInstances(world, worldType, typeContains, limit, predictedOnly));

        [CliGroupCommand(Group, "One ghost's state in each world that has it: type, owner, prediction, and the fields its replicated components send (root and child entities, buffer elements included), or every field of the components named. Requires play mode.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Get(
            [CliArg("ghost_id", "Ghost id, from netcode.ghost list.", Required = true)] int ghostId,
            [CliArg("world", "Only worlds whose name contains this text.")] string world = null,
            [CliArg("world_type", NetcodeCliQueries.WorldTypeArgumentDescription)] string worldType = null,
            [CliArg("components", "Component type names to read instead of the replicated ones, e.g. [\"LocalTransform\"].")] string[] components = null)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.GetGhost(ghostId, world, worldType, NetcodeTracingCliCommands.SplitNames(components)));

        [CliGroupCommand(Group, "Compare a ghost's replicated state on the server with each client, field by field, and list the fields that differ, largest first. Needs separate client and server worlds. Requires play mode.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Diff(
            [CliArg("ghost_id", "Ghost id, from netcode.ghost list.", Required = true)] int ghostId,
            [CliArg("components", "Only these component type names. Replicated ones are still compared on the fields the ghost sends.")] string[] components = null,
            [CliArg("tolerance", "Numbers closer than this count as equal.")] float tolerance = 0.001f,
            [CliArg("limit", "Maximum differing fields listed per client.")] int limit = 50)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.DiffGhost(ghostId, NetcodeTracingCliCommands.SplitNames(components), tolerance, limit));
    }

    /// <summary>The project's global NetcodeConfig asset: group <c>netcode.config</c>.</summary>
    static class NetcodeConfigCliCommands
    {
        const string Group = "netcode.config";

        [CliGroupCommand(Group, "The global NetcodeConfig, which seeds every netcode world: bootstrap, host world mode (single or binary worlds), ClientServerTickRate, ClientTickRate, GhostSendSystemData and transport timeouts, as snake_case field paths with values.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Get()
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.GetConfig());

        [CliGroupCommand(Group, "Set one global NetcodeConfig field by its path from netcode.config get (e.g. client_server_tick_rate.simulation_tick_rate). Saved to the asset; undoable. In play mode, client_server_tick_rate, client_tick_rate and ghost_send_system_data changes also apply to the running worlds.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Set(
            [CliArg("field", "Field path from netcode.config get.", Required = true)] string field,
            [CliArg("value", "New value: a number, true or false, or an enum name.", Required = true)] string value,
            [CliArg("dry_run", "Validate and report the change without saving it.")] bool dryRun = false)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.SetConfig(field, value, dryRun));
    }

    /// <summary>Netcode logging and debug drawers: group <c>netcode.debug</c>.</summary>
    static class NetcodeDebugCliCommands
    {
        const string Group = "netcode.debug";

        [CliGroupCommand(Group, "Override the netcode log level, and optionally dump packets, in every netcode world: now and in later play sessions, like the Play Mode Tools logger settings. Read the logs with console get.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object SetLogLevel(
            [CliArg("level", "Debug, Notify, Warning, Error or Exception.", Required = true)] NetDebug.LogLevelType level,
            [CliArg("dump_packets", "Also write packet dumps (expensive) to the log folder the result names.")] bool dumpPackets = false)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.SetLogLevel(level, dumpPackets));

        [CliGroupCommand(Group, "Remove the log level override set by netcode.debug set_log_level, so worlds use the game's NetcodeDebugConfig or the default.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object ClearLogLevel()
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.ClearLogLevel());

        [CliGroupCommand(Group, "The ghost debug drawers of the Play Mode Tools window (bounding boxes, importance visualizer) and whether each is on.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object ListDrawers()
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.ListDrawers());

        [CliGroupCommand(Group, "Turn a ghost debug drawer on or off, like its Play Mode Tools checkbox; it stays that way in later play sessions. Drawers render in the Game view in play mode; look with capture game_view.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object SetDrawer(
            [CliArg("name", "Drawer name from netcode.debug list_drawers, e.g. Bounding Boxes.", Required = true)] string name,
            [CliArg("enable", "true to draw, false to stop.")] bool enable = true)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.SetDrawer(name, enable));
    }

    /// <summary>Snapshot and prediction metrics, as the Network Profiler shows them: group <c>netcode.profiler</c>.</summary>
    static class NetcodeProfilerCliCommands
    {
        const string Group = "netcode.profiler";

        [CliGroupCommand(Group, "Last captured snapshot per world: total size, ghost count, despawns, and size per ghost type (largest first); RTT and jitter on clients. Starts metrics collection when it's off and waits for the first snapshot. Requires play mode.", Tags = new[] { NetcodeCliCommands.Tag })]
        static async Task<object> GetSnapshotStats(
            [CliArg("world", "Only worlds whose name contains this text.")] string world = null,
            [CliArg("limit", "Maximum ghost types per world.")] int limit = 20,
            [CliArg("world_type", NetcodeCliQueries.WorldTypeArgumentDescription)] string worldType = null,
            [CliArg("timeout", "Seconds to wait for the first snapshot when collection was off.")] double timeoutInSeconds = 10)
        {
            var result = await NetcodeCliQueries.GetSnapshotStatsAsync(world, limit, worldType, NetcodeCliCommands.WaitSeconds(timeoutInSeconds));
            return NetcodeCliOutput.ToWire(result);
        }

        [CliGroupCommand(Group, "Sample client prediction over N frames: predicted ticks per frame (rollback depth), share of frames that re-simulated, RTT, packet loss and the largest prediction errors. Requires play mode with a client world.", Tags = new[] { NetcodeCliCommands.Tag })]
        static async Task<object> GetRollbackMetrics(
            [CliArg("world", "Only client worlds whose name contains this text.")] string world = null,
            [CliArg("frames", "Frames to sample.")] int frames = 120,
            [CliArg("rollback_threshold", "Frames predicting more ticks than this count as rollbacks.")] int rollbackThreshold = 2,
            [CliArg("top_errors", "Number of largest prediction errors to return.")] int topErrors = 10,
            [CliArg("timeout", "Stop sampling after this many seconds even if fewer frames ran.")] double timeoutInSeconds = 30,
            [CliArg("world_type", NetcodeCliQueries.WorldTypeArgumentDescription)] string worldType = null)
        {
            var result = await NetcodeCliQueries.SampleRollbackMetricsAsync(world, frames, rollbackThreshold, topErrors, NetcodeCliCommands.WaitSeconds(timeoutInSeconds), worldType);
            return NetcodeCliOutput.ToWire(result);
        }

        [CliGroupCommand(Group, "Turn off the metrics collection that netcode.profiler get_snapshot_stats and get_rollback_metrics started. Collection started by the Profiler or game code is left on.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Stop(
            [CliArg("world", "Only worlds whose name contains this text.")] string world = null,
            [CliArg("world_type", NetcodeCliQueries.WorldTypeArgumentDescription)] string worldType = null)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.StopMetricsCollection(world, worldType));
    }

    /// <summary>The PlayMode Tools network simulator on client connections: group <c>netcode.simulator</c>.</summary>
    static class NetcodeSimulatorCliCommands
    {
        const string Group = "netcode.simulator";

        [CliGroupCommand(Group, "The network simulator settings (enabled, preset, delay, jitter, loss) and, in play mode, each client world's live state: whether its connection uses the simulator, lag spike and timeout.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Get()
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.GetSimulatorStatus());

        [CliGroupCommand(Group, "Simulate network conditions on client connections: a named preset and/or packet delay, jitter and loss. Applies live to client worlds in play mode, otherwise on the next play mode entry.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Set(
            [CliArg("enable", "Turn the simulator on (true) or off (false).")] bool enable = true,
            [CliArg("preset", "Preset name from netcode.simulator list_presets, e.g. a regional or mobile connection.")] string preset = null,
            [CliArg("delay_ms", "Packet delay in milliseconds, 0-2000. -1 leaves it unchanged.")] int delayMs = -1,
            [CliArg("jitter_ms", "Packet jitter in milliseconds, 0-200. -1 leaves it unchanged.")] int jitterMs = -1,
            [CliArg("drop_percent", "Packet loss in percent, 0-100. -1 leaves it unchanged.")] int dropPercent = -1)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.SetNetworkSimulator(enable, preset, delayMs, jitterMs, dropPercent));

        [CliGroupCommand(Group, "Network condition presets from the Play Mode Tools window (regional broadband, mobile 2G to 5G…) with their delay, jitter and loss, and the current one.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object ListPresets()
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.ListSimulatorPresets());

        [CliGroupCommand(Group, "Drop every packet on client connections for a short time, like the Play Mode Tools Lag Spike button. Needs the simulator on when the clients connected. Requires play mode.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object LagSpike(
            [CliArg("duration_ms", "Spike length in milliseconds, rounded to the nearest the window offers (10 to 120000).")] int durationMs = 500,
            [CliArg("world", "Only client worlds whose name contains this text.")] string world = null)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.StartLagSpike(durationMs, world));

        [CliGroupCommand(Group, "Drop every packet on client connections until turned off, so they time out, like the Play Mode Tools Timeout button. Needs the simulator on when the clients connected. Requires play mode.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Timeout(
            [CliArg("enable", "true to start dropping everything, false to stop.")] bool enable = true,
            [CliArg("world", "Only client worlds whose name contains this text.")] string world = null)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.SetTimeoutSimulation(enable, world));
    }

    /// <summary>The Prediction Tracing Tool: group <c>netcode.tracing</c>.</summary>
    static class NetcodeTracingCliCommands
    {
        const string Group = "netcode.tracing";

        [CliGroupCommand(Group, "Select the systems and components the Prediction Tracing Tool records. Names are type names or full names. Call with no arguments to read the selection.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object SetTargets(
            [CliArg("systems", "ECS systems to trace.")] string[] systems = null,
            [CliArg("components", "Components to trace when present on a ghost.")] string[] components = null,
            [CliArg("required_components", "Components a ghost must have to be traced.")] string[] requiredComponents = null,
            [CliArg("replace", "Clear the current selection first instead of adding to it.")] bool replace = false)
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.SetTracingTargets(SplitNames(systems), SplitNames(components), SplitNames(requiredComponents), replace));

        [CliGroupCommand(Group, "Start a new recording of prediction traces (client vs server state per predicted tick and system), clearing the previous one. Requires play mode with one client and one server world, and targets selected.", Tags = new[] { NetcodeCliCommands.Tag })]
        static async Task<object> Start()
            => NetcodeCliOutput.ToWire(await NetcodeCliQueries.StartPredictionTracingAsync());

        [CliGroupCommand(Group, "Stop recording prediction traces. Read them with netcode.tracing get_traces.", Tags = new[] { NetcodeCliCommands.Tag })]
        static object Stop()
            => NetcodeCliOutput.ToWire(NetcodeCliQueries.StopPredictionTracing());

        [CliGroupCommand(Group, "Process the recorded traces and return the client/server mismatches (system, ghost, component, reason), largest first, and the mispredicted ticks. Works after stopping, in or out of play mode.", Tags = new[] { NetcodeCliCommands.Tag })]
        static async Task<object> GetTraces(
            [CliArg("limit", "Maximum mismatches and ticks returned.")] int limit = 50)
        {
            var result = await NetcodeCliQueries.GetPredictionTracesAsync(limit);
            return NetcodeCliOutput.ToWire(result);
        }

        // Accepts both repeated values and comma-separated lists.
        internal static List<string> SplitNames(string[] names)
            => names == null
                ? new List<string>()
                : names.SelectMany(n => (n ?? string.Empty).Split(',')).Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
    }
}
