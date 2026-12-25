using System.Collections.Generic;

namespace Unity.Netcode.Editor.Cli
{
    // Flat results returned by NetcodeCliQueries. They carry no behaviour so the Unity.NetCode.Editor.CLI
    // commands can serialize them as they are. Nullable values mean "not available", never 0.

    class WorldSummary
    {
        public string Name;
        // server, client, thin_client or host (single world host).
        public string WorldType;
        public ulong SequenceNumber;
        public int ConnectionCount;
        public int InGameConnectionCount;
        public uint? ServerTick;
        public uint? InterpolationTick;
        public int GhostCount;
    }

    class WorldListResult
    {
        public bool IsPlaying;
        public List<WorldSummary> Worlds = new();
    }

    class ConnectionSummary
    {
        public string Entity;
        public int? NetworkId;
        // Netcode handshake state (Connecting, Handshake, Approval, Connected...).
        public string State;
        // Transport connection state, less granular than State.
        public string TransportState;
        public string RemoteEndpoint;
        public bool? UsesRelay;
        // Set when the transport couldn't be queried for this connection (e.g. it is being torn down).
        public string TransportError;
        public bool InGame;
        public float? EstimatedRttMs;
        public float? RttDeviationMs;
        public int? ServerCommandAge;
        public double? SnapshotPacketLossPercent;
    }

    class WorldConnections
    {
        public string World;
        public string WorldType;
        public string LocalEndpoint;
        public List<ConnectionSummary> Connections = new();
    }

    class ConnectionStateResult
    {
        public List<WorldConnections> Worlds = new();
    }

    class GhostTypeSummary
    {
        public string Name;
        // Hash of the ghost type. For baked prefabs this is the prefab asset GUID.
        public string GhostType;
        public string PrefabPath;
        public string DefaultMode;
        public string SupportedModes;
        public int? Importance;
        // Runtime only: whether the prefab entity has been loaded into the world.
        public bool? Loaded;
        public int? InstanceCount;
    }

    class WorldGhostTypes
    {
        public string World;
        public string WorldType;
        public List<GhostTypeSummary> GhostTypes = new();
    }

    class GhostListResult
    {
        // "runtime" when read from live worlds, "assets" when read from ghost prefabs on disk.
        public string Source;
        public List<WorldGhostTypes> Worlds;
        public List<GhostTypeSummary> Prefabs;
        public bool Truncated;
    }

    class GhostFieldInfo
    {
        public string Field;
        public int Quantization;
        public string Smoothing;
        public bool Composite;
        public bool SendData;
        public float MaxSmoothingDistance;
    }

    class GhostComponentInfo
    {
        public string Component;
        // Set when a ghost component variant replaces the default serialization.
        public string Variant;
        // Path of the GameObject in the prefab, from the root.
        public string GameObject;
        // 0 for the GameObject's primary entity, higher for additional entities its bakers create.
        public int EntityIndex;
        public string PrefabType;
        public string SendType;
        public List<GhostFieldInfo> Fields = new();
    }

    // A component whose serialization variant can be chosen on the prefab (the ghost inspector's variant dropdown).
    class GhostVariantInfo
    {
        // Path of the GameObject in the prefab, from the root.
        public string GameObject;
        // 0 for the GameObject's primary entity, higher for additional entities its bakers create.
        public int EntityIndex;
        public string Component;
        public string Current;
        public string Default;
        public List<string> Available = new();
        // True when the prefab overrides the default.
        public bool Overridden;
    }

    class GhostConfigResult
    {
        public string PrefabPath;
        public string GhostType;
        // GhostAuthoringComponent or GhostObject.
        public string AuthoringType;
        // snake_case field name -> value, as netcode set_ghost_config takes them.
        public Dictionary<string, object> Fields = new();
        // Accepted values of the enum fields.
        public Dictionary<string, List<string>> EnumValues = new();
        public int InspectionOverrideCount;
        public List<GhostComponentInfo> Components;
        // Why Components is missing, when it is.
        public string ComponentsError;
        public List<GhostVariantInfo> Variants;
        // Why Variants is missing, when it is.
        public string VariantsError;
        public List<string> Warnings = new();
    }

    class GhostConfigSetResult
    {
        public string PrefabPath;
        public string Field;
        public object Previous;
        public object Value;
        public bool Applied;
        public bool DryRun;
        public List<string> Warnings = new();
    }

    class GhostVariantChangeResult
    {
        public string PrefabPath;
        public string GameObject;
        public string Component;
        public string Previous;
        public string Variant;
        public string Default;
        public bool AddedInspectionComponent;
        public bool Applied;
        public bool DryRun;
        public List<string> Notes = new();
        public List<string> Warnings = new();
    }

    class PlayModeSettingsResult
    {
        public string PlayType;
        public int RequestedThinClients;
        public string PreviousPlayType;
        public int? PreviousRequestedThinClients;
        public bool MultiplayerRolesActive;
        public string AppliesWhen;
    }

    // The PlayMode Tools network simulator: the delay, jitter and loss applied to client connections.
    class SimulatorSettingsSummary
    {
        public bool Enabled;
        public string Preset;
        public int PacketDelayMs;
        public int PacketJitterMs;
        public int PacketDropPercent;
    }

    class NetworkSimulatorResult
    {
        public SimulatorSettingsSummary Previous;
        public SimulatorSettingsSummary Current;
        // Client worlds whose connections picked the change up immediately.
        public List<string> AppliedLiveTo = new();
        public string AppliesWhen;
    }

    class SimulatorStatusResult
    {
        public SimulatorSettingsSummary Settings;
        // Live state per client world, in play mode.
        public List<ClientSimulatorState> Clients = new();
        public string AppliesWhen;
    }

    class ClientSimulatorState
    {
        public string World;
        // False when the client world was created with the simulator off; it needs play mode restarted to use it.
        public bool UsingSimulator;
        public int? LagSpikeMsLeft;
        public float? TimeoutSeconds;
    }

    class SimulatorPresetInfo
    {
        public string Name;
        public string Description;
        public int PacketDelayMs;
        public int PacketJitterMs;
        public int PacketDropPercent;
    }

    class SimulatorPresetListResult
    {
        public string Current;
        public List<SimulatorPresetInfo> Presets = new();
    }

    class SimulatorActionResult
    {
        public string Action;
        public int? DurationMs;
        public List<string> AppliedTo = new();
        // World name and why it was skipped.
        public Dictionary<string, string> Skipped = new();
        public List<string> Notes = new();
    }

    class SessionActionResult
    {
        public string Action;
        public List<string> AppliedTo = new();
        // World name and why it was skipped.
        public Dictionary<string, string> Skipped = new();
        public List<string> Notes = new();
    }

    class WorldReadiness
    {
        public string World;
        public string WorldType;
        public bool Ready;
        public string Reason;
        // Connections with a network id (handshake done), and those of them in game.
        public int Connected;
        public int InGame;
        // Clients only: ghost replication progress (GhostCount).
        public int? GhostsOnServer;
        public int? GhostsReceived;
        public int? GhostsInstantiated;
    }

    class ReadinessResult
    {
        public bool Ready;
        public string Reason;
        public List<WorldReadiness> Worlds = new();
    }

    class WaitReadyResult
    {
        public bool Ready;
        public bool TimedOut;
        public double WaitedSeconds;
        public string Reason;
        public List<WorldReadiness> Worlds = new();
    }

    class NetcodeConfigResult
    {
        public string Path;
        // snake_case field path -> value, e.g. client_tick_rate.interpolation_time_ms.
        public Dictionary<string, object> Fields = new();
        // Accepted values of the enum fields.
        public Dictionary<string, List<string>> EnumValues = new();
        public string AppliesWhen;
    }

    class NetcodeConfigSetResult
    {
        public string Path;
        public string Field;
        public object Previous;
        public object Value;
        public bool DryRun;
        public string AppliesWhen;
        public List<string> AppliedLiveTo = new();
        public List<string> Warnings = new();
    }

    class ConfigIssue
    {
        // error or warning.
        public string Severity;
        public string Code;
        public string Message;
    }

    class NetcodeConfigValidation
    {
        public string Path;
        public int Errors;
        public int Warnings;
        public List<ConfigIssue> Issues = new();
    }

    class AuditIssue
    {
        // error or warning.
        public string Severity;
        public string Code;
        // config or ghosts.
        public string Area;
        // The NetcodeConfig or ghost prefab the issue is about; null for project-wide ghost issues.
        public string Asset;
        public string Message;
    }

    class AuditResult
    {
        public string ConfigPath;
        // Set when ghost prefabs were checked.
        public int? PrefabsScanned;
        public int Errors;
        public int Warnings;
        public bool Truncated;
        public List<AuditIssue> Issues = new();
    }

    class DrawerInfo
    {
        public string Name;
        public bool Enabled;
    }

    class DrawerListResult
    {
        public List<DrawerInfo> Drawers = new();
        // Set by netcode.debug set_drawer: the drawer changed and whether it was on before.
        public string Changed;
        public bool? Previous;
        public string Note;
    }

    class LogOverride
    {
        public bool Active;
        public string LogLevel;
        public bool DumpPackets;
    }

    class LogLevelResult
    {
        public LogOverride Previous;
        public LogOverride Current;
        public string PacketDumpFolder;
        public string AppliesWhen;
    }

    class GhostInstanceSummary
    {
        public int GhostId;
        public string GhostType;
        public uint? SpawnTick;
        public int? OwnerNetworkId;
        // Clients only: whether this client predicts the ghost (otherwise it interpolates it).
        public bool? Predicted;
        // Predicted ghosts only: the tick of the last snapshot applied, and the tick prediction restarts from.
        public uint? AppliedTick;
        public uint? PredictionStartTick;
    }

    class WorldGhostInstances
    {
        public string World;
        public string WorldType;
        public int Total;
        public List<GhostInstanceSummary> Ghosts = new();
    }

    class GhostInstanceListResult
    {
        public bool Truncated;
        public List<WorldGhostInstances> Worlds = new();
    }

    class GhostWorldState
    {
        public string World;
        public string WorldType;
        public string Entity;
        public string GhostType;
        public uint? SpawnTick;
        public int? OwnerNetworkId;
        public bool? Predicted;
        // Component name (child entities prefixed childN/) -> field path -> value.
        public Dictionary<string, object> Components = new();
    }

    class GhostStateResult
    {
        public int GhostId;
        public List<GhostWorldState> Worlds = new();
        public List<string> NotFoundIn = new();
    }

    class FieldDiff
    {
        public string Field;
        public object Server;
        public object Client;
        // Numbers only.
        public double? Delta;
    }

    class ClientGhostDiff
    {
        public string World;
        public bool Found;
        public bool? Predicted;
        public uint? ClientServerTick;
        public uint? InterpolationTick;
        public int MatchingFields;
        public int MismatchCount;
        public List<FieldDiff> Mismatches = new();
        public List<string> MissingOnClient = new();
    }

    class GhostDiffResult
    {
        public int GhostId;
        public string GhostType;
        public string ServerWorld;
        public uint? ServerTick;
        public float Tolerance;
        public List<ClientGhostDiff> Clients = new();
        public string Note;
    }

    class GhostAuditIssue
    {
        // error or warning.
        public string Severity;
        public string Code;
        public string Prefab;
        public string Message;
    }

    class GhostAuditResult
    {
        public int PrefabsScanned;
        public int Errors;
        public int Warnings;
        public bool Truncated;
        public List<GhostAuditIssue> Issues = new();
    }

    class GhostTypeMetrics
    {
        public string Name;
        public uint InstanceCount;
        public uint SizeInBits;
        public float? BitsPerInstance;
        // Server only.
        public uint? ChunkCount;
        // Client only.
        public uint? Uncompressed;
    }

    class WorldSnapshotStats
    {
        public string World;
        public string WorldType;
        public uint? CapturedTick;
        public uint TotalSizeInBits;
        public uint TotalGhostCount;
        public uint? DestroyInstanceCount;
        public uint? DestroySizeInBits;
        public float? RttMs;
        public float? JitterMs;
        public float? CommandAge;
        public float? SnapshotAgeMin;
        public float? SnapshotAgeMax;
        public List<GhostTypeMetrics> GhostTypes = new();
    }

    class SnapshotStatsResult
    {
        // True when this call had to start metrics collection; values arrive after a few ticks.
        public bool MonitorStarted;
        public string Hint;
        public string Note;
        public List<WorldSnapshotStats> Worlds = new();
    }

    class MetricsCollectionResult
    {
        public List<string> StoppedWorlds = new();
        // Worlds whose monitor belongs to the Profiler or game code, so collection stays on there.
        public List<string> KeptWorlds = new();
    }

    class PredictionErrorEntry
    {
        public string Name;
        public float Value;
    }

    class WorldRollbackMetrics
    {
        public string World;
        public int FramesSampled;
        public float AveragePredictedTicksPerFrame;
        public int MaxPredictedTicksPerFrame;
        public int P95PredictedTicksPerFrame;
        // Frames predicting more ticks than RollbackThreshold, i.e. frames that re-simulated after a snapshot.
        public int FramesOverThreshold;
        public float FramesOverThresholdPercent;
        public uint? EffectiveInputLatencyTicks;
        public float? EstimatedRttMs;
        public double? SnapshotPacketLossPercent;
        // Histogram of predicted ticks per frame: key is the tick count, value the number of frames.
        public SortedDictionary<int, int> PredictedTicksHistogram = new();
        public List<PredictionErrorEntry> TopPredictionErrors = new();
    }

    class RollbackMetricsResult
    {
        public int RollbackThreshold;
        public bool MonitorStarted;
        public List<WorldRollbackMetrics> Worlds = new();
        public List<string> Notes = new();
    }

    class TracingTargetsResult
    {
        public List<string> Systems = new();
        public List<string> RequiredComponents = new();
        public List<string> OptionalComponents = new();
        public bool HasValidSelection;
    }

    class TracingStateResult
    {
        public bool Enabled;
        public bool Ready;
        public bool IsPlaying;
        public TracingTargetsResult Targets;
        public List<string> Warnings = new();
    }

    class TraceDiff
    {
        public string System;
        public int? GhostId;
        public string GhostName;
        public string Component;
        public string Reasons;
        public bool ValueChanged;
        public float Amount;
    }

    class TraceTick
    {
        public int Frame;
        public uint Tick;
        public string Reasons;
    }

    class PredictionTracesResult
    {
        public int ClientFrameCount;
        public int ServerTickCount;
        public string Reasons;
        public int DiffCount;
        public List<TraceDiff> Diffs = new();
        public List<TraceTick> MispredictedTicks = new();
        public bool Truncated;
    }
}
