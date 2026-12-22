using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Entities;
using Unity.Netcode.Editor.Tracing.UI;
using Unity.Netcode.Tracing;
using UnityEditor;
using UnityEngine;

namespace Unity.Netcode.Editor.Cli
{
    static partial class NetcodeCliQueries
    {
        const string k_StopTracingFirst = "Prediction tracing is recording. Stop it first (netcode.tracing stop).";

        internal static TracingTargetsResult GetTracingTargets()
        {
            var result = new TracingTargetsResult { HasValidSelection = TracingTargetStore.HasValidSelection() };
            foreach (var target in TracingTargetStore.Targets)
            {
                if (!target.Selected)
                    continue;
                if (target.IsSystem)
                    result.Systems.Add(target.Id.FullName);
                else if (target.Required)
                    result.RequiredComponents.Add(target.Id.FullName);
                else
                    result.OptionalComponents.Add(target.Id.FullName);
            }
            return result;
        }

        /// <summary>
        /// Selects what the Prediction Tracing Tool records, through the same store its window uses, so the
        /// selection persists and shows in the window. Names may be a type's full name or its short name.
        /// Fails without changing anything when a name doesn't resolve.
        /// </summary>
        internal static TracingTargetsResult SetTracingTargets(IReadOnlyCollection<string> systems, IReadOnlyCollection<string> optionalComponents,
            IReadOnlyCollection<string> requiredComponents, bool replace)
        {
            // Nothing to change is a read, which is fine mid-recording.
            if (!replace && IsNullOrEmpty(systems) && IsNullOrEmpty(optionalComponents) && IsNullOrEmpty(requiredComponents))
                return GetTracingTargets();
            if (TracingWindowUtility.IsTracingRunning)
                throw new InvalidOperationException(k_StopTracingFirst);

            var unresolved = new List<string>();
            var systemTypes = ResolveTypes(systems, GetTraceableSystemTypes(), unresolved);
            var componentCandidates = new HashSet<Type>();
            TracingTargetTypes.CollectRegisteredComponentTypes(componentCandidates);
            var optionalTypes = ResolveTypes(optionalComponents, componentCandidates, unresolved);
            var requiredTypes = ResolveTypes(requiredComponents, componentCandidates, unresolved);
            if (unresolved.Count > 0)
                throw new ArgumentException($"Unknown or ambiguous tracing targets: {string.Join("; ", unresolved)}. Systems must be ECS systems and components registered IComponentData types.");

            if (replace)
                TracingTargetStore.SetSelected(TracingTargetStore.Targets.Where(t => t.Selected).Select(t => t.Id.Type).ToList(), false);
            TracingTargetStore.SetSelected(systemTypes, true);
            foreach (var type in optionalTypes)
                TracingTargetStore.SetRequired(type, false);
            foreach (var type in requiredTypes)
                TracingTargetStore.SetRequired(type, true);
            return GetTracingTargets();
        }

        internal static TracingStateResult GetTracingState()
        {
            ref var config = ref TracingDataAccess.Config.Data;
            var result = new TracingStateResult
            {
                Enabled = config.EnableTracing,
                Ready = config.IsTracingEnabledAndReady(),
                IsPlaying = EditorApplication.isPlaying,
                Targets = GetTracingTargets(),
            };
            if (EditorWindow.HasOpenInstances<TracingWindow>())
                result.Warnings.Add("The Prediction Tracing Tool window is open; its record button doesn't reflect starts and stops made from the CLI.");
            return result;
        }

        /// <summary>
        /// Starts a new recording, after clearing the previous one. Checks run before the returned task, so a
        /// rejected start throws straight away.
        /// </summary>
        internal static Task<TracingStateResult> StartPredictionTracingAsync()
        {
            if (!EditorApplication.isPlaying)
                throw new InvalidOperationException("Prediction tracing records running worlds. Enter play mode (editor.playmode start) first.");
            if (!TracingTargetStore.HasValidSelection())
                throw new InvalidOperationException("Tracing needs at least one system and one component selected. Run netcode.tracing set_targets first.");

            var servers = 0;
            var clients = 0;
            foreach (var world in GetNetcodeWorlds(null))
            {
                if (world.IsHost())
                    throw new InvalidOperationException("Prediction tracing doesn't support single world host. Use separate client and server worlds (NetcodeConfig HostWorldMode) and restart play mode.");
                if (world.IsServer())
                    servers++;
                else if (!world.IsThinClient())
                    clients++;
            }
            if (servers != 1 || clients != 1)
                throw new InvalidOperationException($"Prediction tracing needs exactly one server world and one client world (found {servers} and {clients}). Set the play mode type to ClientAndServer (netcode.playmode set --type ClientAndServer) and restart play mode.");
            return StartRecordingAsync();
        }

        static async Task<TracingStateResult> StartRecordingAsync()
        {
            if (!TracingDataAccess.Config.Data.EnableTracing)
            {
                await ClearPreviousRecordingAsync();
                // Same as the window's record button: the new recording traces the selection as it stands now.
                TracingTargetStore.CaptureRecording();
                TracingDataAccess.Config.Data.EnableTracing = true;
            }
            var result = GetTracingState();
            if (!result.Ready)
                result.Warnings.Add("Tracing is on but not recording yet: it starts once the client and server are connected and in game.");
            return result;
        }

        /// <summary>
        /// Drops the previous recording, raw and processed, as the window does before recording again. Otherwise its
        /// traces carry over into the new recording, and having read them can leave the new one blocked. An open
        /// Prediction Tracing Tool window clears its views with it.
        /// </summary>
        internal static async Task ClearPreviousRecordingAsync()
        {
            foreach (var window in Resources.FindObjectsOfTypeAll<TracingWindow>())
                await window.ClearAsync();
            TracingDataAccess.DisposeAllWorldData();
        }

        internal static TracingStateResult StopPredictionTracing()
        {
            TracingDataAccess.Config.Data.EnableTracing = false;
            return GetTracingState();
        }

        /// <summary>
        /// Processes the recorded traces (a client/server diff per predicted tick and system) and summarises
        /// the mismatches. Works in play mode after stopping, and after leaving play mode.
        /// </summary>
        internal static async Task<PredictionTracesResult> GetPredictionTracesAsync(int limit)
        {
            if (limit <= 0)
                throw new ArgumentException("limit must be greater than 0.");
            if (TracingDataAccess.Config.Data.EnableTracing)
                throw new InvalidOperationException(k_StopTracingFirst);

            var data = await TracingDataAccess.GetProcessedWorldsData();
            if (data == null || !data.ClientWorldData.IsCreated || !data.ServerWorldData.IsCreated)
                throw new InvalidOperationException("No traces to read. Either nothing was recorded (traced systems must run in the prediction loop, and tracing only records once the client and server are in game), or a new recording or the Prediction Tracing Tool window interrupted processing. Record with netcode.tracing start, then netcode.tracing stop, and retry.");

            try
            {
                return SummarizeTraces(data, limit);
            }
            finally
            {
                // The processed data blocks new recordings until released. The window releases its own copy,
                // so leave it alone when the window is showing it.
                if (!EditorWindow.HasOpenInstances<TracingWindow>())
                    TracingDataAccess.DisposeProcessedWorldData();
            }
        }

        static PredictionTracesResult SummarizeTraces(TracingDataAccess.ProcessedWorldsData data, int limit)
        {
            var client = data.ClientWorldData;
            var result = new PredictionTracesResult
            {
                ClientFrameCount = client.PerFrameData.IsCreated ? client.PerFrameData.Count : 0,
                ServerTickCount = data.ServerWorldData.PerTickData.IsCreated ? data.ServerWorldData.PerTickData.Count : 0,
                Reasons = client.DiffInfo.DiffReasonFlags.ToString(),
            };

            var ghostNames = new Dictionary<int, string>();
            if (client.GhostNames.IsCreated)
            {
                foreach (var pair in client.GhostNames)
                    ghostNames[pair.Key.value.ghostId] = pair.Value.ToString();
            }

            if (client.DiffInfo.HasDiff)
            {
                var diffs = new List<TraceDiff>();
                foreach (var pair in client.DiffInfo.AggregatesRO)
                {
                    var aggregate = pair.Key;
                    var hasGhost = aggregate.GhostId != DiffAggregate.InvalidGhostId;
                    diffs.Add(new TraceDiff
                    {
                        System = aggregate.System == default ? null : TypeManager.GetSystemType(aggregate.System)?.Name,
                        GhostId = hasGhost ? aggregate.GhostId : null,
                        GhostName = hasGhost && ghostNames.TryGetValue(aggregate.GhostId, out var name) ? name : null,
                        Component = aggregate.Component == TypeIndex.Null ? null : TypeManager.GetType(aggregate.Component)?.Name,
                        Reasons = aggregate.Reasons.ToString(),
                        ValueChanged = aggregate.HasValueChanged,
                        Amount = pair.Value,
                    });
                }
                result.DiffCount = diffs.Count;
                result.Diffs = diffs.OrderByDescending(d => d.ValueChanged).ThenByDescending(d => d.Amount).Take(limit).ToList();
                result.Truncated = diffs.Count > limit;
            }

            if (client.FrameIDs.IsCreated)
            {
                foreach (var frameId in client.FrameIDs)
                {
                    if (!client.PerFrameData.TryGetValue(frameId, out var frame) || !frame.TickIDs.IsCreated)
                        continue;
                    foreach (var tickId in frame.TickIDs)
                    {
                        if (!frame.PerTickData.TryGetValue(tickId, out var tick) || !tick.DiffInfo.HasDiff)
                            continue;
                        if (result.MispredictedTicks.Count >= limit)
                        {
                            result.Truncated = true;
                            return result;
                        }
                        result.MispredictedTicks.Add(new TraceTick
                        {
                            Frame = frameId.value,
                            Tick = tickId.value.IsValid ? tickId.value.TickIndexForValidTick : 0,
                            Reasons = tick.DiffInfo.DiffReasonFlags.ToString(),
                        });
                    }
                }
            }
            return result;
        }

        static bool IsNullOrEmpty(IReadOnlyCollection<string> names) => names == null || names.Count == 0;

        static IEnumerable<Type> GetTraceableSystemTypes()
        {
            return TypeCache.GetTypesDerivedFrom<ComponentSystemBase>()
                .Concat(TypeCache.GetTypesDerivedFrom<ISystem>())
                .Where(TracingTargetTypes.IsTracingEcsSystemType);
        }

        // Matches each name against the candidates' full names first, then short names (case-insensitive).
        static List<Type> ResolveTypes(IReadOnlyCollection<string> names, IEnumerable<Type> candidates, List<string> unresolved)
        {
            var resolved = new List<Type>();
            if (names == null || names.Count == 0)
                return resolved;
            var candidateList = candidates as ICollection<Type> ?? candidates.ToList();
            foreach (var rawName in names)
            {
                var name = rawName?.Trim();
                if (string.IsNullOrEmpty(name))
                    continue;
                var matches = candidateList.Where(t => string.Equals(t.FullName, name, StringComparison.Ordinal)).ToList();
                if (matches.Count == 0)
                    matches = candidateList.Where(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (matches.Count == 1)
                    resolved.Add(matches[0]);
                else if (matches.Count == 0)
                    unresolved.Add($"'{name}' not found");
                else
                    unresolved.Add($"'{name}' is ambiguous ({string.Join(", ", matches.Take(5).Select(t => t.FullName))}); use the full name");
            }
            return resolved;
        }
    }
}
