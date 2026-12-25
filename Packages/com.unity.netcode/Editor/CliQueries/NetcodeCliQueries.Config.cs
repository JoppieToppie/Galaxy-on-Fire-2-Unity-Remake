using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Unity.Collections;
using Unity.Entities;
using Unity.Netcode.Hybrid;
using UnityEditor;

namespace Unity.Netcode.Editor.Cli
{
    static partial class NetcodeCliQueries
    {
        internal const string NoGlobalConfigMessage =
            "No global NetcodeConfig. Netcode creates one when the project opens; open Project Settings > Multiplayer > Netcode for Entities to set it.";

        // ---- NetcodeConfig ----

        /// <summary>The project's global NetcodeConfig: the asset that seeds every netcode world's settings.</summary>
        internal static NetcodeConfig GetGlobalConfig()
        {
            var config = NetcodeClientAndServerSettings.instance.GlobalNetcodeConfig;
            if (config == null)
                config = NetcodeConfig.Global;
            if (config == null)
                throw new InvalidOperationException(NoGlobalConfigMessage);
            return config;
        }

        internal static NetcodeConfigResult GetConfig()
        {
            var config = GetGlobalConfig();
            var result = new NetcodeConfigResult { Path = AssetDatabase.GetAssetPath(config) };
            using var serialized = new SerializedObject(config);
            foreach (var (name, property) in ConfigFields(serialized))
            {
                result.Fields[name] = ReadValue(property);
                if (property.propertyType == SerializedPropertyType.Enum)
                    result.EnumValues[name] = property.enumNames.ToList();
            }
            result.AppliesWhen = ConfigAppliesWhen();
            return result;
        }

        /// <summary>
        /// Sets one NetcodeConfig field, by its snake_case path from <see cref="GetConfig"/> (e.g.
        /// client_tick_rate.interpolation_time_ms). Undoable and saved to the asset. In play mode, client_tick_rate and
        /// ghost_send_system_data changes are also pushed to the running worlds, as the inspector's Apply buttons do, and
        /// client_server_tick_rate changes to the running servers.
        /// </summary>
        internal static NetcodeConfigSetResult SetConfig(string field, string value, bool dryRun)
        {
            if (string.IsNullOrWhiteSpace(field))
                throw new ArgumentException("Pass the field to set. List them with netcode.config get.");
            var config = GetGlobalConfig();
            var name = field.Trim().ToLowerInvariant();
            using var serialized = new SerializedObject(config);
            var fields = ConfigFields(serialized).ToDictionary(f => f.Name, f => f.Property);
            if (!fields.TryGetValue(name, out var property))
            {
                var near = fields.Keys.Where(k => k.Contains(name) || name.Contains(k.Split('.').Last())).Take(8).ToList();
                throw new ArgumentException($"Unknown field '{field}'.{(near.Count > 0 ? $" Did you mean: {string.Join(", ", near)}?" : "")} List them with netcode.config get.");
            }

            var result = new NetcodeConfigSetResult
            {
                Path = AssetDatabase.GetAssetPath(config),
                Field = name,
                Previous = ReadValue(property),
                DryRun = dryRun,
            };
            WriteValue(property, value, name);
            result.Value = ReadValue(property);
            ValidateConfigChange(name, property, result.Warnings);
            var tickRateErrors = new List<string>();
            if (name.StartsWith(k_TickRatePrefix, StringComparison.Ordinal))
            {
                tickRateErrors = TickRateErrors(PreviewTickRate(config, name, value));
                foreach (var error in tickRateErrors)
                    result.Warnings.Add($"client_server_tick_rate: {error}. Netcode refuses this tick rate at runtime; fix it with another netcode.config set.");
            }
            if (dryRun)
                return result;

            serialized.ApplyModifiedProperties();
            // Saving writes the deprecated global flag too; keep it right, as the config inspector does.
            config.m_IsGlobalConfig = config == NetcodeClientAndServerSettings.instance.GlobalNetcodeConfig;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssetIfDirty(config);
            result.AppliesWhen = ConfigAppliesWhen();
            if (EditorApplication.isPlaying)
                result.AppliedLiveTo = ApplyConfigLive(config, name, tickRateErrors.Count == 0, result.Warnings);
            return result;
        }

        const string k_TickRatePrefix = "client_server_tick_rate.";

        // The tick rate the config would have with one field changed, defaults resolved as the runtime does.
        static ClientServerTickRate PreviewTickRate(NetcodeConfig config, string field, string value)
        {
            var copy = UnityEngine.Object.Instantiate(config);
            try
            {
                using var serialized = new SerializedObject(copy);
                var property = ConfigFields(serialized).First(f => f.Name == field).Property;
                WriteValue(property, value, field);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                var tickRate = copy.ClientServerTickRate;
                tickRate.ResolveDefaults();
                return tickRate;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }

        static List<string> TickRateErrors(ClientServerTickRate tickRate)
        {
            FixedList4096Bytes<FixedString64Bytes> errors = default;
            tickRate.ValidateAll(ref errors);
            var messages = new List<string>();
            foreach (var error in errors)
                messages.Add(error.ToString());
            return messages;
        }

        static List<string> ApplyConfigLive(NetcodeConfig config, string field, bool tickRateValid, List<string> warnings)
        {
            var applied = new List<string>();
            if (field.StartsWith(k_TickRatePrefix, StringComparison.Ordinal))
            {
                if (!tickRateValid)
                {
                    warnings.Add("Not applied to the running servers, because the tick rate is invalid.");
                    return applied;
                }
                var tickRate = config.ClientServerTickRate;
                tickRate.ResolveDefaults();
                return ApplyTickRateToServers(tickRate, warnings);
            }
            if (field.StartsWith("client_tick_rate.", StringComparison.Ordinal))
            {
                foreach (var world in GetNetcodeWorlds(null, requireAny: false, worldType: "client"))
                {
                    using var query = world.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<ClientTickRate>());
                    if (query.TryGetSingletonEntity<ClientTickRate>(out var entity))
                    {
                        world.EntityManager.SetComponentData(entity, config.ClientTickRate);
                        applied.Add(world.Name);
                    }
                }
            }
            else if (field.StartsWith("ghost_send_system_data.", StringComparison.Ordinal))
            {
                foreach (var world in GetNetcodeWorlds(null, requireAny: false, worldType: "server"))
                {
                    using var query = world.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<GhostSendSystemData>());
                    if (query.TryGetSingletonEntity<GhostSendSystemData>(out var entity))
                    {
                        world.EntityManager.SetComponentData(entity, config.GhostSendSystemData);
                        applied.Add(world.Name);
                    }
                }
            }
            return applied;
        }

        /// <summary>
        /// Gives the running servers (and hosts) a new tick rate. Clients keep the rate they got in their handshake,
        /// and ghosts already loaded keep the send interval worked out from the old rate; the warnings call both out.
        /// </summary>
        internal static List<string> ApplyTickRateToServers(ClientServerTickRate tickRate, List<string> warnings)
        {
            var applied = new List<string>();
            var connected = 0;
            var staleSendIntervals = false;
            foreach (var world in GetNetcodeWorlds(null, requireAny: false, worldType: "server"))
            {
                var em = world.EntityManager;
                using var query = em.CreateEntityQuery(ComponentType.ReadWrite<ClientServerTickRate>());
                if (!query.TryGetSingletonEntity<ClientServerTickRate>(out var entity))
                    continue;
                var previous = em.GetComponentData<ClientServerTickRate>(entity);
                previous.ResolveDefaults();
                // GhostCollectionSystem works out each ghost type's MaxSendRate interval in ticks when it loads the
                // prefab, and GhostSendSystem copies it into chunk state; neither follows a later rate change.
                if ((previous.SimulationTickRate != tickRate.SimulationTickRate || previous.NetworkTickRate != tickRate.NetworkTickRate) && HasLoadedGhostTypes(em))
                    staleSendIntervals = true;
                em.SetComponentData(entity, tickRate);
                applied.Add(world.Name);
                using var connections = em.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamConnection>());
                connected += connections.CalculateEntityCount();
            }
            if (connected > 0)
                warnings.Add($"{connected} client connection(s) received the old tick rate during their handshake and keep it, so they drift from the server. Reconnect them (netcode.session reconnect) or restart play mode.");
            if (staleSendIntervals)
                warnings.Add("Ghost types already loaded keep the MaxSendRate interval (in ticks) worked out from the old simulation and network rates, so their send rate changes with the new tick rate. Restart play mode for MaxSendRate to apply at the new rate.");
            return applied;
        }

        static bool HasLoadedGhostTypes(EntityManager em)
        {
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<GhostCollection>());
            return query.TryGetSingletonEntity<GhostCollection>(out var collection)
                && em.HasBuffer<GhostCollectionPrefabSerializer>(collection)
                && em.GetBuffer<GhostCollectionPrefabSerializer>(collection, true).Length > 0;
        }

        static string ConfigAppliesWhen() => EditorApplication.isPlaying
            ? "Saved to the asset. client_server_tick_rate, client_tick_rate and ghost_send_system_data changes apply to the running worlds now; the rest when worlds are next created (editor.playmode stop, then start)."
            : "Saved to the asset. Applies when the netcode worlds are next created (editor.playmode start).";

        static void ValidateConfigChange(string name, SerializedProperty property, List<string> warnings)
        {
            if (property.propertyType == SerializedPropertyType.Integer && property.longValue < -1)
                warnings.Add($"{name} is negative; most netcode settings treat 0 as \"use the default\".");
            if (name.StartsWith("ghost_send_system_data.", StringComparison.Ordinal) && property.propertyType == SerializedPropertyType.Boolean && property.boolValue
                && (name.EndsWith("per_component_profiling") || name.EndsWith("force_pre_serialize") || name.EndsWith("force_single_baseline")))
                warnings.Add($"{name} is a debug or tuning setting that costs CPU or bandwidth; turn it off again when you're done.");
        }

        /// <summary>
        /// Checks the global NetcodeConfig the way its inspector does: the tick rate rules netcode enforces at runtime,
        /// debug settings left on, and transport timeouts that work against each other.
        /// </summary>
        internal static NetcodeConfigValidation ValidateConfig()
        {
            var result = new NetcodeConfigValidation();
            NetcodeConfig config;
            try
            {
                config = GetGlobalConfig();
            }
            catch (InvalidOperationException e)
            {
                result.Issues.Add(new ConfigIssue { Severity = "error", Code = "NO_GLOBAL_CONFIG", Message = e.Message });
                result.Errors = 1;
                return result;
            }
            result.Path = AssetDatabase.GetAssetPath(config);

            void Add(string severity, string code, string message)
            {
                result.Issues.Add(new ConfigIssue { Severity = severity, Code = code, Message = message });
                if (severity == "error")
                    result.Errors++;
                else
                    result.Warnings++;
            }

            // The runtime resolves defaults before validating, so do the same with a copy.
            var tickRate = config.ClientServerTickRate;
            tickRate.ResolveDefaults();
            foreach (var error in TickRateErrors(tickRate))
                Add("error", "TICK_RATE", $"client_server_tick_rate: {error}.");

            var send = config.GhostSendSystemData;
            if (send.EnablePerComponentProfiling)
                Add("warning", "PER_COMPONENT_PROFILING", "ghost_send_system_data.enable_per_component_profiling is on, which costs server CPU.");
            if (send.ForcePreSerialize)
                Add("warning", "FORCE_PRE_SERIALIZE", "ghost_send_system_data.force_pre_serialize is on (a debug setting), which costs server CPU.");
            if (send.ForceSingleBaseline)
                Add("warning", "FORCE_SINGLE_BASELINE", "ghost_send_system_data.force_single_baseline is on, which costs bandwidth, often significantly.");

            if (config.DisconnectTimeoutMS > 0 && config.HeartbeatTimeoutMS >= config.DisconnectTimeoutMS)
                Add("warning", "HEARTBEAT_TIMEOUT", "heartbeat_timeout_ms is not below disconnect_timeout_ms, so quiet connections are dropped before a heartbeat keeps them alive.");
            if (config.ReconnectionTimeoutMS > 0 && config.DisconnectTimeoutMS > 0 && config.ReconnectionTimeoutMS >= config.DisconnectTimeoutMS)
                Add("warning", "RECONNECTION_TIMEOUT", "reconnection_timeout_ms should be below disconnect_timeout_ms, or the connection is dropped before it tries to reconnect.");
            if (config.EnableClientServerBootstrap != NetcodeConfig.AutomaticBootstrapSetting.EnableAutomaticBootstrap)
                Add("warning", "BOOTSTRAP_DISABLED", "enable_client_server_bootstrap is off, so entering play mode creates no netcode worlds unless game code does.");
            return result;
        }

        /// <summary>
        /// Runs the NetcodeConfig checks (<see cref="ValidateConfig"/>), the ghost prefab checks
        /// (<see cref="AuditGhosts"/>), or both, and returns their issues as one list, config first.
        /// </summary>
        internal static AuditResult Audit(string scope, string folder, int limit)
        {
            var normalized = string.IsNullOrWhiteSpace(scope) ? "all" : scope.Trim().ToLowerInvariant();
            if (normalized is not ("all" or "config" or "ghosts"))
                throw new ArgumentException("scope must be all, config or ghosts.");
            if (limit <= 0)
                throw new ArgumentException("limit must be greater than 0.");

            var result = new AuditResult();
            var issues = new List<AuditIssue>();
            if (normalized != "ghosts")
            {
                var config = ValidateConfig();
                result.ConfigPath = config.Path;
                result.Errors += config.Errors;
                result.Warnings += config.Warnings;
                issues.AddRange(config.Issues.Select(i => new AuditIssue { Severity = i.Severity, Code = i.Code, Area = "config", Asset = config.Path, Message = i.Message }));
            }
            if (normalized != "config")
            {
                var ghosts = AuditGhosts(folder, limit);
                result.PrefabsScanned = ghosts.PrefabsScanned;
                result.Errors += ghosts.Errors;
                result.Warnings += ghosts.Warnings;
                result.Truncated = ghosts.Truncated;
                issues.AddRange(ghosts.Issues.Select(i => new AuditIssue { Severity = i.Severity, Code = i.Code, Area = "ghosts", Asset = i.Prefab, Message = i.Message }));
            }
            if (issues.Count > limit)
                result.Truncated = true;
            result.Issues = issues.Take(limit).ToList();
            return result;
        }

        // Every editable leaf field of the config, keyed by snake_case path ("client_tick_rate.interpolation_time_ms").
        static IEnumerable<(string Name, SerializedProperty Property)> ConfigFields(SerializedObject serialized)
        {
            var iterator = serialized.GetIterator();
            var enterChildren = true;
            while (iterator.NextVisible(enterChildren))
            {
                enterChildren = iterator.propertyType == SerializedPropertyType.Generic && !iterator.isArray;
                if (iterator.propertyPath == "m_Script" || iterator.name.StartsWith("m_IsGlobalConfig", StringComparison.Ordinal))
                    continue;
                switch (iterator.propertyType)
                {
                    case SerializedPropertyType.Integer:
                    case SerializedPropertyType.Boolean:
                    case SerializedPropertyType.Float:
                    case SerializedPropertyType.Enum:
                    case SerializedPropertyType.String:
                        yield return (ToSnakePath(iterator.propertyPath), iterator.Copy());
                        break;
                }
            }
        }

        static object ReadValue(SerializedProperty property) => property.propertyType switch
        {
            SerializedPropertyType.Integer => property.longValue,
            SerializedPropertyType.Boolean => property.boolValue,
            SerializedPropertyType.Float => (object)Math.Round(property.doubleValue, 6),
            SerializedPropertyType.Enum => property.enumValueIndex >= 0 && property.enumValueIndex < property.enumNames.Length ? property.enumNames[property.enumValueIndex] : property.intValue.ToString(CultureInfo.InvariantCulture),
            SerializedPropertyType.String => property.stringValue,
            _ => null,
        };

        static void WriteValue(SerializedProperty property, string value, string name)
        {
            var text = value?.Trim() ?? string.Empty;
            switch (property.propertyType)
            {
                case SerializedPropertyType.Integer:
                    if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
                        throw new ArgumentException($"{name} takes a whole number, not '{value}'.");
                    property.longValue = integer;
                    // byte, ushort and uint fields wrap rather than fail; refuse what didn't fit.
                    if (property.longValue != integer)
                        throw new ArgumentException($"{value} is out of range for {name}.");
                    break;
                case SerializedPropertyType.Float:
                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                        throw new ArgumentException($"{name} takes a number, not '{value}'.");
                    property.doubleValue = number;
                    break;
                case SerializedPropertyType.Boolean:
                    property.boolValue = text.ToLowerInvariant() switch
                    {
                        "true" or "1" or "on" or "yes" => true,
                        "false" or "0" or "off" or "no" => false,
                        _ => throw new ArgumentException($"{name} takes true or false, not '{value}'."),
                    };
                    break;
                case SerializedPropertyType.Enum:
                    var names = property.enumNames;
                    var index = Array.FindIndex(names, n => string.Equals(n, text, StringComparison.OrdinalIgnoreCase));
                    if (index < 0)
                        throw new ArgumentException($"{name} takes one of {string.Join(", ", names)}, not '{value}'.");
                    property.enumValueIndex = index;
                    break;
                case SerializedPropertyType.String:
                    property.stringValue = value ?? string.Empty;
                    break;
            }
        }

        static string ToSnakePath(string propertyPath) => string.Join(".", propertyPath.Split('.').Select(ToSnakeCase));

        const string k_BackingFieldSuffix = ">k__BackingField";

        internal static string ToSnakeCase(string name)
        {
            // A serialized auto-property ([field: SerializeField]) is stored as "<Name>k__BackingField".
            if (name.StartsWith("<", StringComparison.Ordinal) && name.EndsWith(k_BackingFieldSuffix, StringComparison.Ordinal))
                name = name.Substring(1, name.Length - 1 - k_BackingFieldSuffix.Length);
            if (name.StartsWith("m_", StringComparison.Ordinal))
                name = name.Substring(2);
            var builder = new StringBuilder(name.Length + 8);
            for (var i = 0; i < name.Length; i++)
            {
                var c = name[i];
                if (char.IsUpper(c))
                {
                    // Keep acronyms together: "ConnectTimeoutMS" -> "connect_timeout_ms".
                    var startsWord = i > 0 && (!char.IsUpper(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1])));
                    if (startsWord && builder.Length > 0 && builder[builder.Length - 1] != '_')
                        builder.Append('_');
                    builder.Append(char.ToLowerInvariant(c));
                }
                else
                {
                    builder.Append(c);
                }
            }
            return builder.ToString();
        }

        // ---- Logging ----

        /// <summary>
        /// Overrides the netcode log level (and packet dumps) in every netcode world, the same as the Play Mode Tools
        /// logger settings: applies to running worlds within a tick and to later play sessions, until cleared.
        /// </summary>
        internal static LogLevelResult SetLogLevel(NetDebug.LogLevelType level, bool dumpPackets)
        {
            RequireDefined(level, "level");
            var result = new LogLevelResult { Previous = CurrentLogOverride() };
            MultiplayerPlayModePreferences.ApplyLoggerSettings = true;
            MultiplayerPlayModePreferences.TargetLogLevel = level;
            MultiplayerPlayModePreferences.TargetShouldDumpPackets = dumpPackets;
            result.Current = CurrentLogOverride();
            result.PacketDumpFolder = dumpPackets ? NetDebug.LogFolderForPlatform() : null;
            result.AppliesWhen = "Now, in every running netcode world, and in later play sessions until netcode.debug clear_log_level. Editor only; builds use the NetcodeDebugConfig component.";
            return result;
        }

        internal static LogLevelResult ClearLogLevel()
        {
            var result = new LogLevelResult { Previous = CurrentLogOverride() };
            MultiplayerPlayModePreferences.ApplyLoggerSettings = false;
            result.Current = CurrentLogOverride();
            result.AppliesWhen = "Now. Worlds use the game's NetcodeDebugConfig component, or the default level.";
            return result;
        }

        static LogOverride CurrentLogOverride() => new LogOverride
        {
            Active = MultiplayerPlayModePreferences.ApplyLoggerSettings,
            LogLevel = MultiplayerPlayModePreferences.ApplyLoggerSettings ? MultiplayerPlayModePreferences.TargetLogLevel.ToString() : null,
            DumpPackets = MultiplayerPlayModePreferences.ApplyLoggerSettings && MultiplayerPlayModePreferences.TargetShouldDumpPackets,
        };

        // ---- Debug drawers ----

        internal const string DrawerNote =
            "Drawers render in the Game view in play mode: Bounding Boxes needs separate client and server worlds; " +
            "Importance Visualizer shows the server's importance for the first connection. Look with capture game_view.";

        /// <summary>The ghost debug drawers listed in the Play Mode Tools window, and whether each is on.</summary>
        internal static DrawerListResult ListDrawers()
        {
            var result = new DrawerListResult { Note = DrawerNote };
            foreach (var drawer in DebugGhostDrawer.CustomDrawers)
                result.Drawers.Add(new DrawerInfo { Name = drawer.Name, Enabled = drawer.Enabled });
            return result;
        }

        /// <summary>
        /// Turns a ghost debug drawer on or off, as its Play Mode Tools checkbox does. Saved in the editor
        /// preferences, so it stays that way in later play sessions.
        /// </summary>
        internal static DrawerListResult SetDrawer(string name, bool enable)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Pass the drawer's name. List them with netcode.debug list_drawers.");
            var key = NormalizeName(name);
            var drawer = DebugGhostDrawer.CustomDrawers.FirstOrDefault(d => NormalizeName(d.Name) == key);
            if (drawer == null)
                throw new ArgumentException($"No drawer named '{name}'. Drawers: {string.Join(", ", DebugGhostDrawer.CustomDrawers.Select(d => d.Name))}.");

            var previous = drawer.Enabled;
            drawer.Enabled = enable;
            drawer.EditorSave();
            var result = ListDrawers();
            result.Changed = drawer.Name;
            result.Previous = previous;
            return result;
        }
    }
}
