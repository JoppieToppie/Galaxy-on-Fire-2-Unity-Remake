using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using UnityEditor;

namespace Unity.Netcode.Editor.Cli
{
    static partial class NetcodeCliQueries
    {
        internal static PlayModeSettingsResult GetPlayModeSettings()
        {
            return new PlayModeSettingsResult
            {
                PlayType = MultiplayerPlayModePreferences.RequestedPlayType.ToString(),
                RequestedThinClients = MultiplayerPlayModePreferences.RequestedNumThinClients,
                MultiplayerRolesActive = AreMultiplayerRolesActive(),
                AppliesWhen = PlayModeSettingsApplyWhen(),
            };
        }

        static SimulatorSettingsSummary GetSimulatorSettings() => new SimulatorSettingsSummary
        {
            Enabled = MultiplayerPlayModePreferences.SimulatorEnabled,
            Preset = MultiplayerPlayModePreferences.CurrentNetworkSimulatorPreset,
            PacketDelayMs = MultiplayerPlayModePreferences.PacketDelayMs,
            PacketJitterMs = MultiplayerPlayModePreferences.PacketJitterMs,
            PacketDropPercent = MultiplayerPlayModePreferences.PacketDropPercentage,
        };

        // Every preset the Play Mode Tools window can show, whichever group it currently displays.
        internal static List<SimulatorPreset> GetSimulatorPresets()
        {
            var presets = new List<SimulatorPreset>();
            SimulatorPreset.AppendBaseSimulatorPresets(presets);
            SimulatorPreset.AppendAdditionalPCSimulatorPresets(presets);
            SimulatorPreset.AppendAdditionalMobileSimulatorProfiles(presets);
            return presets;
        }

        /// <summary>
        /// Sets the PlayMode Tools network simulator: a named preset, explicit values (which make the preset
        /// custom), or both, values winning. Negative values leave a setting unchanged. In play mode the change is
        /// pushed to client connections the same way the Play Mode Tools window does it.
        /// </summary>
        internal static NetworkSimulatorResult SetNetworkSimulator(bool enable, string preset, int delayMs, int jitterMs, int dropPercent)
        {
            if (delayMs > 2000)
                throw new ArgumentException("delay_ms must be at most 2000 (-1 leaves it unchanged).");
            if (jitterMs > 200)
                throw new ArgumentException("jitter_ms must be at most 200 (-1 leaves it unchanged).");
            if (dropPercent > 100)
                throw new ArgumentException("drop_percent must be at most 100 (-1 leaves it unchanged).");

            SimulatorPreset? chosen = null;
            if (!string.IsNullOrWhiteSpace(preset))
            {
                var presets = GetSimulatorPresets();
                var match = presets.Where(p => string.Equals(p.Name, preset.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
                if (match.Count == 0)
                    throw new ArgumentException($"Unknown preset '{preset}'. Presets: {string.Join(", ", presets.Select(p => p.Name).Distinct())}.");
                chosen = match[0];
            }

            var result = new NetworkSimulatorResult { Previous = GetSimulatorSettings() };
            MultiplayerPlayModePreferences.SimulatorEnabled = enable;
            if (chosen.HasValue)
            {
                MultiplayerPlayModePreferences.CurrentNetworkSimulatorPreset = chosen.Value.Name;
                MultiplayerPlayModePreferences.ApplySimulatorPresetToPrefs(chosen.Value);
            }
            if (delayMs >= 0 || jitterMs >= 0 || dropPercent >= 0)
            {
                if (delayMs >= 0)
                    MultiplayerPlayModePreferences.PacketDelayMs = delayMs;
                if (jitterMs >= 0)
                    MultiplayerPlayModePreferences.PacketJitterMs = jitterMs;
                if (dropPercent >= 0)
                    MultiplayerPlayModePreferences.PacketDropPercentage = dropPercent;
                MultiplayerPlayModePreferences.CurrentNetworkSimulatorPreset = SimulatorPreset.k_CustomProfileKey;
            }
            result.Current = GetSimulatorSettings();

            if (!EditorApplication.isPlaying)
            {
                result.AppliesWhen = "On the next play mode entry.";
                return result;
            }
            // Same as the window: the play mode connection system re-applies the simulator parameters to its driver.
            foreach (var world in GetNetcodeWorlds(null, requireAny: false))
            {
                if (!world.IsClient())
                    continue;
                var connectionSystem = world.GetExistingSystemManaged<MultiplayerClientPlayModeConnectionSystem>();
                if (connectionSystem == null)
                    continue;
                connectionSystem.UpdateSimulator = true;
                result.AppliedLiveTo.Add(world.Name);
            }
            result.AppliesWhen = result.AppliedLiveTo.Count > 0
                ? "Now, for the listed client worlds. A client world whose network driver was created with the simulator off only gets it on the next play mode entry; reconnecting reuses the driver."
                : "On the next play mode entry (editor.playmode stop, then editor.playmode start).";
            return result;
        }

        internal static SimulatorStatusResult GetSimulatorStatus()
        {
            var result = new SimulatorStatusResult
            {
                Settings = GetSimulatorSettings(),
                AppliesWhen = EditorApplication.isPlaying
                    ? "netcode.simulator set applies live to client worlds using the simulator; client worlds created with it off need play mode restarted."
                    : "On the next play mode entry.",
            };
            foreach (var (world, system) in ClientConnectionSystems(null))
            {
                result.Clients.Add(new ClientSimulatorState
                {
                    World = world.Name,
                    UsingSimulator = system.IsAnyUsingSimulator,
                    LagSpikeMsLeft = system.IsSimulatingLagSpike ? system.LagSpikeMillisecondsLeft : null,
                    TimeoutSeconds = system.IsSimulatingTimeout ? system.TimeoutSimulationDurationSeconds : null,
                });
            }
            return result;
        }

        internal static SimulatorPresetListResult ListSimulatorPresets()
        {
            var result = new SimulatorPresetListResult { Current = MultiplayerPlayModePreferences.CurrentNetworkSimulatorPreset };
            var seen = new HashSet<string>();
            foreach (var preset in GetSimulatorPresets())
            {
                if (preset.IsCustom || !seen.Add(preset.Name))
                    continue;
                result.Presets.Add(new SimulatorPresetInfo
                {
                    Name = preset.Name,
                    Description = string.IsNullOrWhiteSpace(preset.Tooltip) ? null : preset.Tooltip,
                    PacketDelayMs = preset.PacketDelayMs,
                    PacketJitterMs = preset.PacketJitterMs,
                    PacketDropPercent = preset.PacketLossPercent,
                });
            }
            return result;
        }

        /// <summary>
        /// Drops every packet on the client connections for about <paramref name="durationMs"/> (rounded to the
        /// nearest duration the Play Mode Tools window offers), the same as its Lag Spike button.
        /// </summary>
        internal static SimulatorActionResult StartLagSpike(int durationMs, string worldFilter)
        {
            var durations = MultiplayerPlayModeWindow.k_LagSpikeDurationsSeconds;
            if (durationMs < durations[0] || durationMs > durations[^1])
                throw new ArgumentException($"duration_ms must be between {durations[0]} and {durations[^1]}.");
            var index = 0;
            for (var i = 1; i < durations.Length; i++)
            {
                if (Math.Abs(durations[i] - durationMs) < Math.Abs(durations[index] - durationMs))
                    index = i;
            }

            var result = new SimulatorActionResult { Action = "lag_spike", DurationMs = durations[index] };
            if (durations[index] != durationMs)
                result.Notes.Add($"Rounded to {durations[index]} ms, the nearest duration the Play Mode Tools window offers: {string.Join(", ", durations)}.");
            var clients = RequireSimulatedClients(worldFilter, "simulate a lag spike", result);
            MultiplayerPlayModePreferences.LagSpikeSelectionIndex = index;
            foreach (var (world, system) in clients)
            {
                if (system.IsSimulatingLagSpike)
                {
                    result.Skipped[world.Name] = $"A lag spike is already running ({system.LagSpikeMillisecondsLeft} ms left).";
                    continue;
                }
                system.ToggleLagSpikeSimulator();
                result.AppliedTo.Add(world.Name);
            }
            return result;
        }

        /// <summary>Drops every packet on the client connections until turned off, so they time out.</summary>
        internal static SimulatorActionResult SetTimeoutSimulation(bool enable, string worldFilter)
        {
            var result = new SimulatorActionResult { Action = enable ? "timeout_on" : "timeout_off" };
            foreach (var (world, system) in RequireSimulatedClients(worldFilter, enable ? "simulate a timeout" : "stop a timeout", result))
            {
                if (system.IsSimulatingTimeout == enable)
                {
                    result.Skipped[world.Name] = enable ? "Already timing out." : "Wasn't timing out.";
                    continue;
                }
                system.ToggleTimeoutSimulation();
                result.AppliedTo.Add(world.Name);
            }
            if (enable && result.AppliedTo.Count > 0)
                result.Notes.Add("Connections time out after the transport's disconnect timeout. Turn it off with netcode.simulator timeout false.");
            return result;
        }

        // Client and thin client worlds with the play mode connection system that drives the window's simulator buttons.
        static List<(World World, MultiplayerClientPlayModeConnectionSystem System)> ClientConnectionSystems(string worldFilter)
        {
            var systems = new List<(World, MultiplayerClientPlayModeConnectionSystem)>();
            foreach (var world in GetNetcodeWorlds(worldFilter, requireAny: false))
            {
                if (!world.IsClient())
                    continue;
                var system = world.GetExistingSystemManaged<MultiplayerClientPlayModeConnectionSystem>();
                if (system != null && system.Enabled)
                    systems.Add((world, system));
            }
            return systems;
        }

        static List<(World World, MultiplayerClientPlayModeConnectionSystem System)> RequireSimulatedClients(string worldFilter, string action, SimulatorActionResult result)
        {
            if (!EditorApplication.isPlaying)
                throw new InvalidOperationException($"Can only {action} in play mode. Enter it with editor.playmode start.");
            var all = ClientConnectionSystems(worldFilter);
            if (all.Count == 0)
                throw new InvalidOperationException($"No client world to {action} on. A single world host has no client connection; use separate client and server worlds, or connect a Multiplayer Play Mode player.");
            var simulated = new List<(World, MultiplayerClientPlayModeConnectionSystem)>();
            foreach (var (world, system) in all)
            {
                if (system.IsAnyUsingSimulator)
                    simulated.Add((world, system));
                else
                    result.Skipped[world.Name] = "Created with the simulator off, and reconnecting keeps that network driver. Turn it on (netcode.simulator set), then restart play mode.";
            }
            if (simulated.Count == 0)
                throw new InvalidOperationException($"Can't {action}: the client connections don't use the network simulator. Turn it on with netcode.simulator set, then restart play mode (editor.playmode stop, editor.playmode start).");
            return simulated;
        }

        /// <summary>Sets the play mode type, the thin client count, or both. Omitted (null) settings are left unchanged.</summary>
        internal static PlayModeSettingsResult SetPlayModeSettings(ClientServerBootstrap.PlayType? playType, int? thinClientCount)
        {
            if (playType == null && thinClientCount == null)
                throw new ArgumentException("Pass type, thin_client_count or both. Read the current settings with netcode.playmode get_settings.");
            // Check everything before writing anything, so a rejected call changes nothing.
            if (playType.HasValue)
                RequireDefined(playType.Value, "type");
            if (thinClientCount is < 0 || thinClientCount > ClientServerBootstrap.k_MaxNumThinClients)
                throw new ArgumentException($"thin_client_count must be between 0 and {ClientServerBootstrap.k_MaxNumThinClients}.");

            var previousType = MultiplayerPlayModePreferences.RequestedPlayType;
            var previousThinClients = MultiplayerPlayModePreferences.RequestedNumThinClients;
            if (playType.HasValue)
                MultiplayerPlayModePreferences.RequestedPlayType = playType.Value;
            if (thinClientCount.HasValue)
                MultiplayerPlayModePreferences.RequestedNumThinClients = thinClientCount.Value;

            var result = GetPlayModeSettings();
            result.PreviousPlayType = previousType.ToString();
            result.PreviousRequestedThinClients = previousThinClients;
            if (result.RequestedThinClients > 0 && MultiplayerPlayModePreferences.RequestedPlayType == ClientServerBootstrap.PlayType.Server)
                result.AppliesWhen += " Thin clients are only created when the play mode type is ClientAndServer or Client.";
            return result;
        }

        static string PlayModeSettingsApplyWhen()
        {
            // The Play Mode Tools window drives AutomaticThinClientWorldsUtility while it's open; otherwise the
            // worlds are only created by ClientServerBootstrap when play mode starts.
            if (!EditorApplication.isPlaying)
                return "On the next play mode entry.";
            return EditorWindow.HasOpenInstances<MultiplayerPlayModeWindow>()
                ? "Thin client count applies now (the Play Mode Tools window is open); play mode type applies on the next play mode entry."
                : "On the next play mode entry (editor.playmode stop, then editor.playmode start). Open Window > Multiplayer > Play Mode Tools to apply thin client changes live.";
        }

        static bool AreMultiplayerRolesActive()
        {
#if UNITY_USE_MULTIPLAYER_ROLES
            return Unity.Multiplayer.Editor.EditorMultiplayerRolesManager.EnableMultiplayerRoles;
#else
            return false;
#endif
        }
    }
}
