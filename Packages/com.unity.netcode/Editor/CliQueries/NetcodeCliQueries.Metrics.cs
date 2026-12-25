using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Entities;
using Unity.Netcode.NetcodeTime;
using UnityEditor;
using UnityEngine;

namespace Unity.Netcode.Editor.Cli
{
    static partial class NetcodeCliQueries
    {
        // The same component set ProfilerMetricsCollector creates, plus SnapshotMetrics, so both readers share it.
        static readonly ComponentType[] k_MonitorComponents =
        {
            ComponentType.ReadWrite<GhostMetricsMonitor>(),
            ComponentType.ReadWrite<NetworkMetrics>(),
            ComponentType.ReadWrite<SnapshotMetrics>(),
            ComponentType.ReadWrite<GhostNames>(),
            ComponentType.ReadWrite<GhostMetrics>(),
            ComponentType.ReadWrite<PredictionErrorNames>(),
            ComponentType.ReadWrite<PredictionErrorMetrics>(),
        };

        // Names the monitors the CLI creates, so netcode.profiler stop removes only those.
        internal const string CliMonitorName = "MetricsMonitor (CLI)";

        internal const string MetricsCollectionNote =
            "Metrics collection stays on (a small per-tick cost) until play mode ends or netcode.profiler stop. " +
            "Enabling the Profiler replaces the CLI's monitor with its own and logs a warning about it.";

        /// <summary>
        /// Makes sure the world has a <see cref="GhostMetricsMonitor"/>, which is what turns on metrics collection.
        /// Returns true when one had to be created; it reports data from the next collected tick onwards.
        /// When the Profiler is enabled, ProfilerMetricsCollector owns the monitor and this reuses it.
        /// </summary>
        internal static bool EnsureMetricsMonitor(World world)
        {
            var em = world.EntityManager;
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<GhostMetricsMonitor>());
            if (query.CalculateEntityCount() > 0)
                return false;
            var entity = em.CreateEntity(k_MonitorComponents);
            em.SetName(entity, CliMonitorName);
            return true;
        }

        /// <summary>
        /// The world's <see cref="GhostMetricsMonitor"/> entity; false when collection is off.
        /// Throws when there are several: netcode then collects nothing, as it reads the monitor as a singleton.
        /// </summary>
        static bool TryGetMetricsMonitor(World world, out Entity monitor)
        {
            var em = world.EntityManager;
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<GhostMetricsMonitor>());
            var count = query.CalculateEntityCount();
            if (count > 1)
            {
                using var entities = query.ToEntityArray(Allocator.Temp);
                var names = string.Join(", ", entities.Select(e => em.GetName(e)).Select(n => string.IsNullOrEmpty(n) ? "unnamed" : $"'{n}'"));
                throw new InvalidOperationException(
                    $"{world.Name} has {count} GhostMetricsMonitor entities ({names}), so netcode collects no metrics in it. " +
                    "Keep one: disable the Profiler's netcode modules, or stop game code from creating its own monitor.");
            }
            return query.TryGetSingletonEntity<GhostMetricsMonitor>(out monitor);
        }

        /// <summary>
        /// Removes the metrics monitors the CLI created, which turns collection off again. Monitors created by
        /// the Profiler or by game code are left alone. Returns the worlds it stopped collection in.
        /// </summary>
        internal static MetricsCollectionResult StopMetricsCollection(string worldFilter, string worldType = null)
        {
            var result = new MetricsCollectionResult();
            foreach (var world in GetNetcodeWorlds(worldFilter, requireAny: false, worldType: worldType))
            {
                var em = world.EntityManager;
                using var query = em.CreateEntityQuery(ComponentType.ReadOnly<GhostMetricsMonitor>());
                using var entities = query.ToEntityArray(Allocator.Temp);
                foreach (var entity in entities)
                {
                    if (em.GetName(entity) != CliMonitorName)
                    {
                        result.KeptWorlds.Add(world.Name);
                        continue;
                    }
                    em.DestroyEntity(entity);
                    result.StoppedWorlds.Add(world.Name);
                }
            }
            return result;
        }

        /// <summary>
        /// Reads the last captured snapshot of each world. Where collection was off, this starts it and, in play mode,
        /// waits until every world has captured a snapshot (or <paramref name="timeoutSeconds"/> passes), so one call
        /// returns data.
        /// </summary>
        internal static async Task<SnapshotStatsResult> GetSnapshotStatsAsync(string worldFilter, int limit, string worldType, float timeoutSeconds)
        {
            ValidateWaitTimeout(timeoutSeconds);
            var first = GetSnapshotStats(worldFilter, limit, worldType);
            if (!first.MonitorStarted || !EditorApplication.isPlaying || EditorApplication.isPaused)
                return first;

            // The first captured tick is stamped before any samples exist, so wait for the capture to move on once.
            var firstCaptures = new Dictionary<string, uint>();
            var captured = await WaitUntilAsync(() => AllMonitorsCaptured(worldFilter, worldType, firstCaptures), timeoutSeconds);
            var result = GetSnapshotStats(worldFilter, limit, worldType);
            result.MonitorStarted = true;
            result.Hint = captured ? null : "Metrics collection was started but not every world captured a snapshot in time. Call netcode.profiler get_snapshot_stats again.";
            return result;
        }

        /// <summary>
        /// True once every selected world's monitor has captured a tick after the first one it captured, which is when
        /// it holds samples. <paramref name="firstCaptures"/> remembers each world's first captured tick between calls.
        /// </summary>
        static bool AllMonitorsCaptured(string worldFilter, string worldType, Dictionary<string, uint> firstCaptures)
        {
            foreach (var world in GetNetcodeWorlds(worldFilter, requireAny: false, worldType: worldType))
            {
                if (world.IsThinClient())
                    continue;
                if (!TryGetMetricsMonitor(world, out var monitorEntity))
                    return false;
                var monitor = world.EntityManager.GetComponentData<GhostMetricsMonitor>(monitorEntity);
                if (!monitor.CapturedTick.IsValid)
                    return false;
                var tick = monitor.CapturedTick.TickIndexForValidTick;
                if (!firstCaptures.TryGetValue(world.Name, out var first))
                {
                    firstCaptures[world.Name] = tick;
                    return false;
                }
                if (tick == first)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Polls <paramref name="condition"/> on every editor update without blocking the main thread. Completes with
        /// true when it holds, false when <paramref name="timeoutSeconds"/> passes or play mode stops first.
        /// </summary>
        internal static Task<bool> WaitUntilAsync(Func<bool> condition, float timeoutSeconds)
        {
            var completion = new TaskCompletionSource<bool>();
            var deadline = EditorApplication.timeSinceStartup + timeoutSeconds;

            void Tick()
            {
                try
                {
                    if (condition())
                    {
                        EditorApplication.update -= Tick;
                        completion.TrySetResult(true);
                    }
                    else if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup >= deadline)
                    {
                        EditorApplication.update -= Tick;
                        completion.TrySetResult(false);
                    }
                }
                catch (Exception e)
                {
                    EditorApplication.update -= Tick;
                    completion.TrySetException(e);
                }
            }

            EditorApplication.update += Tick;
            return completion.Task;
        }

        internal static SnapshotStatsResult GetSnapshotStats(string worldFilter, int limit, string worldType = null)
        {
            if (limit <= 0)
                throw new ArgumentException("limit must be greater than 0.");
            var result = new SnapshotStatsResult();
            foreach (var world in GetNetcodeWorlds(worldFilter, worldType: worldType))
            {
                // Thin clients skip stats collection entirely (GhostStatsCollectionSystem).
                if (world.IsThinClient())
                    continue;
                if (EnsureMetricsMonitor(world))
                {
                    result.MonitorStarted = true;
                    continue;
                }
                result.Worlds.Add(ReadSnapshotStats(world, limit));
            }

            if (result.MonitorStarted)
                result.Hint = "Metrics collection was off and has been started. Call netcode.profiler get_snapshot_stats again after a few ticks.";
            result.Note = MetricsCollectionNote;
            return result;
        }

        static WorldSnapshotStats ReadSnapshotStats(World world, int limit)
        {
            var em = world.EntityManager;
            TryGetMetricsMonitor(world, out var monitorEntity);
            var monitor = em.GetComponentData<GhostMetricsMonitor>(monitorEntity);
            var stats = new WorldSnapshotStats
            {
                World = world.Name,
                WorldType = GetWorldType(world),
                CapturedTick = ToTick(monitor.CapturedTick),
            };

            if (em.HasComponent<SnapshotMetrics>(monitorEntity))
            {
                var snapshot = em.GetComponentData<SnapshotMetrics>(monitorEntity);
                stats.DestroyInstanceCount = snapshot.DestroyInstanceCount;
                stats.DestroySizeInBits = snapshot.DestroySizeInBits;
            }

            if (world.IsClient() && em.HasComponent<NetworkMetrics>(monitorEntity))
            {
                var network = em.GetComponentData<NetworkMetrics>(monitorEntity);
                stats.RttMs = network.Rtt;
                stats.JitterMs = network.Jitter;
                stats.CommandAge = network.CommandAge;
                stats.SnapshotAgeMin = network.SnapshotAgeMin;
                stats.SnapshotAgeMax = network.SnapshotAgeMax;
            }

            if (em.HasBuffer<GhostMetrics>(monitorEntity) && em.HasBuffer<GhostNames>(monitorEntity))
            {
                var metrics = em.GetBuffer<GhostMetrics>(monitorEntity, true);
                var names = em.GetBuffer<GhostNames>(monitorEntity, true);
                var perType = new List<GhostTypeMetrics>(metrics.Length);
                for (var i = 0; i < metrics.Length; i++)
                {
                    var m = metrics[i];
                    stats.TotalSizeInBits += m.SizeInBits;
                    stats.TotalGhostCount += m.InstanceCount;
                    if (m.InstanceCount == 0 && m.SizeInBits == 0)
                        continue;
                    perType.Add(new GhostTypeMetrics
                    {
                        Name = i < names.Length ? names[i].Name.ToString() : $"#{i}",
                        InstanceCount = m.InstanceCount,
                        SizeInBits = m.SizeInBits,
                        BitsPerInstance = m.InstanceCount > 0 ? m.SizeInBits / (float)m.InstanceCount : null,
                        ChunkCount = world.IsServer() ? m.ChunkCount : null,
                        Uncompressed = world.IsServer() ? null : m.Uncompressed,
                    });
                }
                stats.GhostTypes = perType.OrderByDescending(t => t.SizeInBits).Take(limit).ToList();
            }
            return stats;
        }

        /// <summary>
        /// Accumulates how many ticks each client world predicts per frame. A frame that predicts more ticks than
        /// <see cref="RollbackThreshold"/> rolled back to an older snapshot tick and re-simulated forward.
        /// Call <see cref="Sample"/> once per frame, then <see cref="Build"/>.
        /// </summary>
        internal class RollbackSampler
        {
            readonly Dictionary<string, List<int>> m_Samples = new();
            readonly string m_WorldFilter;
            readonly string m_WorldType;
            int m_LastFrame = -1;

            internal int RollbackThreshold { get; }
            internal bool MonitorStarted { get; private set; }

            internal RollbackSampler(string worldFilter, int rollbackThreshold, string worldType = null)
            {
                if (rollbackThreshold < 1)
                    throw new ArgumentException("rollback_threshold must be at least 1.");
                m_WorldFilter = worldFilter;
                m_WorldType = worldType;
                RollbackThreshold = rollbackThreshold;
                var anyClient = false;
                foreach (var world in ClientWorlds())
                {
                    anyClient = true;
                    MonitorStarted |= EnsureMetricsMonitor(world);
                }
                if (!anyClient)
                    throw new InvalidOperationException("No client world. Rollback only happens on clients; set the play mode type to ClientAndServer or Client (netcode.playmode set --type ClientAndServer) and enter play mode.");
            }

            IEnumerable<World> ClientWorlds()
            {
                foreach (var world in GetNetcodeWorlds(m_WorldFilter, worldType: m_WorldType))
                {
                    if (world.IsClient() && !world.IsThinClient() && !world.IsServer())
                        yield return world;
                }
            }

            /// <summary>Records the current frame. Returns false when this frame was already recorded.</summary>
            internal bool Sample(bool dedupeByFrame = true)
            {
                if (dedupeByFrame)
                {
                    if (Time.frameCount == m_LastFrame)
                        return false;
                    m_LastFrame = Time.frameCount;
                }

                foreach (var world in ClientWorlds())
                {
                    if (!TryGetSingleton(world.EntityManager, out NetworkTime time) || !time.ServerTick.IsValid)
                        continue;
                    if (!m_Samples.TryGetValue(world.Name, out var samples))
                        m_Samples[world.Name] = samples = new List<int>();
                    samples.Add(time.NumPredictedTicksExpected);
                }
                return true;
            }

            internal RollbackMetricsResult Build(int topErrors)
            {
                var result = new RollbackMetricsResult { RollbackThreshold = RollbackThreshold, MonitorStarted = MonitorStarted };
                foreach (var world in ClientWorlds())
                {
                    var worldResult = new WorldRollbackMetrics { World = world.Name };
                    if (m_Samples.TryGetValue(world.Name, out var samples) && samples.Count > 0)
                    {
                        var sorted = samples.OrderBy(s => s).ToList();
                        worldResult.FramesSampled = samples.Count;
                        worldResult.AveragePredictedTicksPerFrame = (float)samples.Average();
                        worldResult.MaxPredictedTicksPerFrame = sorted[^1];
                        worldResult.P95PredictedTicksPerFrame = sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(sorted.Count * 0.95) - 1)];
                        worldResult.FramesOverThreshold = samples.Count(s => s > RollbackThreshold);
                        worldResult.FramesOverThresholdPercent = 100f * worldResult.FramesOverThreshold / samples.Count;
                        foreach (var sample in samples)
                        {
                            worldResult.PredictedTicksHistogram.TryGetValue(sample, out var count);
                            worldResult.PredictedTicksHistogram[sample] = count + 1;
                        }
                    }

                    var em = world.EntityManager;
                    if (TryGetSingleton(em, out NetworkTime time))
                        worldResult.EffectiveInputLatencyTicks = time.EffectiveInputLatencyTicks;
                    using (var ackQuery = em.CreateEntityQuery(ComponentType.ReadOnly<NetworkSnapshotAck>()))
                    {
                        if (ackQuery.TryGetSingleton(out NetworkSnapshotAck ack))
                        {
                            worldResult.EstimatedRttMs = ack.EstimatedRTT;
                            worldResult.SnapshotPacketLossPercent = ack.SnapshotPacketLoss.CombinedPacketLossPercent * 100.0;
                        }
                    }
                    worldResult.TopPredictionErrors = ReadPredictionErrors(world, topErrors);
                    result.Worlds.Add(worldResult);
                }

                if (MonitorStarted)
                    result.Notes.Add("Metrics collection was off and has been started, so prediction errors may be empty. Call again for them.");
                result.Notes.Add(MetricsCollectionNote);
                result.Notes.Add("Predicted ticks per frame is NetworkTime.NumPredictedTicksExpected. It is 1-2 when the client only predicts new ticks; larger values mean it rolled back to the last received snapshot and re-simulated. Netcode has no direct rollback or missed-prediction counter.");
                return result;
            }
        }

        /// <summary>
        /// Samples rollback depth on every editor frame for <paramref name="frames"/> frames (or until
        /// <paramref name="timeoutSeconds"/>), without blocking the main thread.
        /// </summary>
        internal static Task<RollbackMetricsResult> SampleRollbackMetricsAsync(string worldFilter, int frames, int rollbackThreshold, int topErrors, float timeoutSeconds, string worldType = null)
        {
            if (frames < 1 || frames > 10_000)
                throw new ArgumentException("frames must be between 1 and 10000.");
            ValidateWaitTimeout(timeoutSeconds);
            if (!EditorApplication.isPlaying)
                throw new InvalidOperationException("Rollback is sampled from running frames. Enter play mode (editor.playmode start) first.");
            if (EditorApplication.isPaused)
                throw new InvalidOperationException("Play mode is paused, so no frames run. Unpause (editor.playmode pause) and retry.");

            var sampler = new RollbackSampler(worldFilter, rollbackThreshold, worldType);
            var completion = new TaskCompletionSource<RollbackMetricsResult>();
            var deadline = EditorApplication.timeSinceStartup + timeoutSeconds;
            var sampled = 0;

            void Tick()
            {
                try
                {
                    if (!EditorApplication.isPlaying)
                        throw new InvalidOperationException("Play mode stopped while sampling.");
                    if (sampler.Sample())
                        sampled++;
                    if (sampled >= frames || EditorApplication.timeSinceStartup >= deadline)
                    {
                        EditorApplication.update -= Tick;
                        completion.TrySetResult(sampler.Build(topErrors));
                    }
                }
                catch (Exception e)
                {
                    EditorApplication.update -= Tick;
                    completion.TrySetException(e);
                }
            }

            EditorApplication.update += Tick;
            return completion.Task;
        }

        static List<PredictionErrorEntry> ReadPredictionErrors(World world, int top)
        {
            var errors = new List<PredictionErrorEntry>();
            var em = world.EntityManager;
            if (top <= 0 || !TryGetMetricsMonitor(world, out var monitor))
                return errors;
            if (!em.HasBuffer<PredictionErrorMetrics>(monitor) || !em.HasBuffer<PredictionErrorNames>(monitor))
                return errors;
            var values = em.GetBuffer<PredictionErrorMetrics>(monitor, true);
            var names = em.GetBuffer<PredictionErrorNames>(monitor, true);
            for (var i = 0; i < values.Length && i < names.Length; i++)
            {
                if (values[i].Value > 0)
                    errors.Add(new PredictionErrorEntry { Name = names[i].Name.ToString(), Value = values[i].Value });
            }
            return errors.OrderByDescending(e => e.Value).Take(top).ToList();
        }
    }
}
