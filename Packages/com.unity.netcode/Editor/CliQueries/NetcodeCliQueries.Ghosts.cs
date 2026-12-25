using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Collections;
using Unity.Entities;
using Unity.Netcode.LowLevel.Unsafe;
using Unity.Netcode.NetcodeTime;
using UnityEditor;
using UnityEngine;

namespace Unity.Netcode.Editor.Cli
{
    static partial class NetcodeCliQueries
    {
        // ---- Ghost instances ----

        /// <summary>
        /// Ghost instances in each world: ghost id, type, owner, and on clients whether the world predicts it, with
        /// the prediction ticks of predicted ghosts. <paramref name="predictedOnly"/> keeps client worlds and their
        /// predicted ghosts only.
        /// </summary>
        internal static GhostInstanceListResult ListGhostInstances(string worldFilter, string worldType, string typeContains, int limit, bool predictedOnly = false)
        {
            if (limit <= 0)
                throw new ArgumentException("limit must be greater than 0.");
            var result = new GhostInstanceListResult();
            var anyClient = false;
            foreach (var world in GetNetcodeWorlds(worldFilter, worldType: worldType))
            {
                if (world.IsThinClient())
                    continue;
                // Only client worlds predict; the server, and a single world host, are authoritative.
                var predicts = world.IsClient() && !world.IsServer();
                anyClient |= predicts;
                if (predictedOnly && !predicts)
                    continue;
                var em = world.EntityManager;
                var typeNames = GetGhostTypeNamesByIndex(em);
                using var query = em.CreateEntityQuery(ComponentType.ReadOnly<GhostInstance>());
                using var entities = query.ToEntityArray(Allocator.Temp);
                using var instances = query.ToComponentDataArray<GhostInstance>(Allocator.Temp);
                var worldResult = new WorldGhostInstances { World = world.Name, WorldType = GetWorldType(world) };
                foreach (var i in Enumerable.Range(0, entities.Length).OrderBy(index => instances[index].ghostId))
                {
                    var entity = entities[i];
                    var instance = instances[i];
                    var type = typeNames.TryGetValue(instance.ghostType, out var name) ? name : instance.ghostType.ToString();
                    if (!string.IsNullOrEmpty(typeContains) && type.IndexOf(typeContains, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    var predicted = predicts && em.HasComponent<PredictedGhost>(entity);
                    if (predictedOnly && !predicted)
                        continue;
                    worldResult.Total++;
                    if (worldResult.Ghosts.Count >= limit)
                    {
                        result.Truncated = true;
                        continue;
                    }
                    var summary = new GhostInstanceSummary
                    {
                        GhostId = instance.ghostId,
                        GhostType = type,
                        SpawnTick = ToTick(instance.spawnTick),
                        OwnerNetworkId = em.HasComponent<GhostOwner>(entity) ? em.GetComponentData<GhostOwner>(entity).NetworkId : null,
                        Predicted = predicts ? predicted : null,
                    };
                    if (predicted)
                    {
                        var prediction = em.GetComponentData<PredictedGhost>(entity);
                        summary.AppliedTick = ToTick(prediction.AppliedTick);
                        summary.PredictionStartTick = ToTick(prediction.PredictionStartTick);
                    }
                    worldResult.Ghosts.Add(summary);
                }
                result.Worlds.Add(worldResult);
            }
            if (predictedOnly && !anyClient)
                throw new InvalidOperationException("No client world. Predicted ghosts only exist on clients; set the play mode type to ClientAndServer or Client (netcode.playmode set --type ClientAndServer) and enter play mode.");
            return result;
        }

        /// <summary>
        /// One ghost's state in each world that has it: type, owner, prediction, and the values of its replicated
        /// components (or of the components named in <paramref name="components"/>), on the root and child entities.
        /// </summary>
        internal static GhostStateResult GetGhost(int ghostId, string worldFilter, string worldType, IReadOnlyList<string> components)
        {
            var result = new GhostStateResult { GhostId = ghostId };
            foreach (var world in GetNetcodeWorlds(worldFilter, worldType: worldType))
            {
                if (world.IsThinClient())
                    continue;
                if (TryFindGhost(world, ghostId, out var entity))
                    result.Worlds.Add(ReadGhostState(world, entity, components, everyFieldOfNamed: true, k_MaxBufferElementsShown));
                else
                    result.NotFoundIn.Add(world.Name);
            }
            if (result.Worlds.Count == 0)
                throw new ArgumentException($"No ghost with id {ghostId} in {string.Join(", ", result.NotFoundIn)}. List ghost ids with netcode.ghost list.");
            return result;
        }

        /// <summary>
        /// Compares a ghost's replicated state on the server with each client, field by field. Numbers differing by
        /// more than <paramref name="tolerance"/> and other values that differ are reported as mismatches.
        /// </summary>
        internal static GhostDiffResult DiffGhost(int ghostId, IReadOnlyList<string> components, float tolerance, int limit)
        {
            if (tolerance < 0)
                throw new ArgumentException("tolerance must be 0 or more.");
            if (limit <= 0)
                throw new ArgumentException("limit must be greater than 0.");

            var servers = GetNetcodeWorlds(null, worldType: "server");
            var server = servers.FirstOrDefault(w => TryFindGhost(w, ghostId, out _));
            if (server == null)
                throw new ArgumentException($"No ghost with id {ghostId} on the server ({string.Join(", ", servers.Select(w => w.Name))}). List ghost ids with netcode.ghost list --world_type server.");
            TryFindGhost(server, ghostId, out var serverEntity);
            var serverState = ReadGhostState(server, serverEntity, components, everyFieldOfNamed: false, int.MaxValue);
            var serverValues = FlattenState(serverState);

            var result = new GhostDiffResult
            {
                GhostId = ghostId,
                GhostType = serverState.GhostType,
                ServerWorld = server.Name,
                ServerTick = TryGetSingleton(server.EntityManager, out NetworkTime serverTime) ? ToTick(serverTime.ServerTick) : null,
                Tolerance = tolerance,
            };
            var clients = GetNetcodeWorlds(null, requireAny: false, worldType: "client").Where(w => !w.IsServer()).ToList();
            if (clients.Count == 0)
                throw new InvalidOperationException("No client world to compare with. A single world host has no separate client state; use separate client and server worlds or a Multiplayer Play Mode player (and run netcode.ghost get there).");

            foreach (var client in clients)
            {
                var diff = new ClientGhostDiff { World = client.Name };
                if (TryGetSingleton(client.EntityManager, out NetworkTime clientTime))
                {
                    diff.ClientServerTick = ToTick(clientTime.ServerTick);
                    diff.InterpolationTick = ToTick(clientTime.InterpolationTick);
                }
                if (!TryFindGhost(client, ghostId, out var clientEntity))
                {
                    diff.Found = false;
                    result.Clients.Add(diff);
                    continue;
                }
                diff.Found = true;
                var clientState = ReadGhostState(client, clientEntity, components, everyFieldOfNamed: false, int.MaxValue);
                diff.Predicted = clientState.Predicted;
                var clientValues = FlattenState(clientState);
                foreach (var (key, serverValue) in serverValues)
                {
                    if (!clientValues.TryGetValue(key, out var clientValue))
                    {
                        diff.MissingOnClient.Add(key);
                        continue;
                    }
                    if (ValuesMatch(serverValue, clientValue, tolerance, out var delta))
                    {
                        diff.MatchingFields++;
                        continue;
                    }
                    diff.MismatchCount++;
                    diff.Mismatches.Add(new FieldDiff { Field = key, Server = serverValue, Client = clientValue, Delta = delta });
                }
                diff.Mismatches = diff.Mismatches.OrderByDescending(m => m.Delta ?? double.MaxValue).Take(limit).ToList();
                result.Clients.Add(diff);
            }

            result.Note = "Both sides are read now, not at the same tick: interpolated ghosts trail the server by the interpolation delay, and predicted ghosts run ahead of it, so moving values differ a little. Persistent or large differences point to a desync; trace them with netcode.tracing.";
            return result;
        }

        static bool TryFindGhost(World world, int ghostId, out Entity entity)
        {
            var em = world.EntityManager;
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<GhostInstance>());
            using var entities = query.ToEntityArray(Allocator.Temp);
            using var instances = query.ToComponentDataArray<GhostInstance>(Allocator.Temp);
            for (var i = 0; i < entities.Length; i++)
            {
                if (instances[i].ghostId == ghostId)
                {
                    entity = entities[i];
                    return true;
                }
            }
            entity = Entity.Null;
            return false;
        }

        /// <summary>
        /// Reads a ghost's replicated components, or the components named in <paramref name="componentFilter"/>. Only
        /// the fields the ghost sends are read, unless <paramref name="everyFieldOfNamed"/> asks for every field of
        /// the named components. Buffers show at most <paramref name="maxBufferElements"/> elements.
        /// </summary>
        static GhostWorldState ReadGhostState(World world, Entity root, IReadOnlyList<string> componentFilter, bool everyFieldOfNamed, int maxBufferElements)
        {
            var em = world.EntityManager;
            var instance = em.GetComponentData<GhostInstance>(root);
            var typeNames = GetGhostTypeNamesByIndex(em);
            var state = new GhostWorldState
            {
                World = world.Name,
                WorldType = GetWorldType(world),
                Entity = root.ToString(),
                GhostType = typeNames.TryGetValue(instance.ghostType, out var name) ? name : instance.ghostType.ToString(),
                SpawnTick = ToTick(instance.spawnTick),
                OwnerNetworkId = em.HasComponent<GhostOwner>(root) ? em.GetComponentData<GhostOwner>(root).NetworkId : null,
                Predicted = world.IsClient() && !world.IsServer() ? em.HasComponent<PredictedGhost>(root) : null,
            };

            TryGetSingleton(em, out GhostComponentSerializerCollectionData serializers);
            var replicated = GetReplicatedComponents(em, instance.ghostType, serializers);
            // Indexed as the ghost collection's EntityIndex: the root, then its linked entities.
            var entities = new List<Entity>();
            if (em.HasBuffer<LinkedEntityGroup>(root))
            {
                foreach (var linked in em.GetBuffer<LinkedEntityGroup>(root, true))
                    entities.Add(linked.Value);
            }
            if (entities.Count == 0 || entities[0] != root)
                entities.Insert(0, root);

            var namedComponents = componentFilter != null && componentFilter.Count > 0;
            for (var index = 0; index < entities.Count; index++)
            {
                var entity = entities[index];
                if (!em.Exists(entity))
                    continue;
                using var types = em.GetComponentTypes(entity);
                foreach (var type in types)
                {
                    var managedType = type.GetManagedType();
                    if (managedType == null || !managedType.IsValueType || type.IsSharedComponent)
                        continue;
                    var named = namedComponents && componentFilter.Any(f => managedType.Name.Equals(f, StringComparison.OrdinalIgnoreCase) || managedType.FullName.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (namedComponents && !named)
                        continue;
                    // While the ghost type isn't in the collection yet, assume the type's default serializer.
                    var serialized = default(ReplicatedComponent);
                    var isReplicated = replicated != null
                        ? replicated.TryGetValue((index, type.TypeIndex), out serialized) && serialized.Strategy.IsSerialized != 0
                        : IsReplicated(serializers, type);
                    var strategy = serialized.Strategy;
                    // The enabled bit, when the serializer sends it (else the type's attribute, before the collection is ready).
                    var enabledBit = isReplicated && type.IsEnableable
                        && (replicated != null ? serialized.SendsEnabledBit : managedType.GetCustomAttribute<GhostEnabledBitAttribute>() != null);
                    if (!named && !isReplicated)
                        continue;
                    // A null layout reads every field: for components that aren't replicated, and for named ones
                    // when asked to. Otherwise only the fields the ghost sends are read.
                    Type layout = null;
                    if (isReplicated && !(named && everyFieldOfNamed))
                        layout = replicated != null ? SerializedLayout(managedType, strategy) : managedType;
                    var key = index == 0 ? managedType.Name : $"child{index}/{managedType.Name}";
                    try
                    {
                        state.Components[key] = ReadComponent(em, entity, type, managedType, layout, maxBufferElements, enabledBit);
                    }
                    catch (Exception e)
                    {
                        state.Components[key] = new Dictionary<string, object> { ["error"] = e.Message };
                    }
                }
            }
            return state;
        }

        // Replicated: some serialization strategy for the type sends data.
        static bool IsReplicated(GhostComponentSerializerCollectionData serializers, ComponentType type)
        {
            if (!serializers.SerializationStrategies.IsCreated)
                return false;
            foreach (var strategy in serializers.SerializationStrategies)
            {
                if (strategy.Component.TypeIndex == type.TypeIndex && strategy.IsSerialized != 0)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// The components this ghost type replicates, keyed by entity index (0 is the root) and type, with the
        /// serialization strategy, and so the variant, the ghost collection uses for each, and whether it sends the
        /// enabled bit. Null while the ghost type isn't in the collection.
        /// </summary>
        static Dictionary<(int EntityIndex, TypeIndex Type), ReplicatedComponent> GetReplicatedComponents(EntityManager em, int ghostType, GhostComponentSerializerCollectionData serializers)
        {
            if (ghostType < 0 || !serializers.SerializationStrategies.IsCreated)
                return null;
            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<GhostCollection>());
            if (!query.TryGetSingletonEntity<GhostCollection>(out var collection)
                || !em.HasBuffer<GhostCollectionPrefabSerializer>(collection)
                || !em.HasBuffer<GhostCollectionComponentIndex>(collection)
                || !em.HasBuffer<GhostComponentSerializer.State>(collection))
                return null;
            var prefabSerializers = em.GetBuffer<GhostCollectionPrefabSerializer>(collection, true);
            if (ghostType >= prefabSerializers.Length)
                return null;
            var componentIndices = em.GetBuffer<GhostCollectionComponentIndex>(collection, true);
            var states = em.GetBuffer<GhostComponentSerializer.State>(collection, true);
            var strategies = serializers.SerializationStrategies;
            var prefab = prefabSerializers[ghostType];
            var replicated = new Dictionary<(int, TypeIndex), ReplicatedComponent>();
            for (var i = prefab.FirstComponent; i < prefab.FirstComponent + prefab.NumComponents && i < componentIndices.Length; i++)
            {
                var componentIndex = componentIndices[i];
                if (componentIndex.SerializerIndex < 0 || componentIndex.SerializerIndex >= states.Length)
                    continue;
                var serializer = states[componentIndex.SerializerIndex];
                if (serializer.SerializationStrategyIndex < 0 || serializer.SerializationStrategyIndex >= strategies.Length)
                    continue;
                replicated[(componentIndex.EntityIndex, serializer.ComponentType.TypeIndex)] = new ReplicatedComponent
                {
                    Strategy = strategies[serializer.SerializationStrategyIndex],
                    SendsEnabledBit = serializer.SerializesEnabledBit != 0,
                };
            }
            return replicated;
        }

        struct ReplicatedComponent
        {
            public ComponentTypeSerializationStrategy Strategy;
            public bool SendsEnabledBit;
        }

        // The type whose [GhostField]s say what is sent: the variant, or the component itself for its default serializer.
        static Type SerializedLayout(Type componentType, ComponentTypeSerializationStrategy strategy)
        {
            if (strategy.IsDefaultSerializer != 0)
                return componentType;
            return FindVariantType(componentType, strategy.Hash, strategy.DisplayName.ToString(), out _) ?? componentType;
        }

        static readonly MethodInfo k_GetComponentData = typeof(EntityManager).GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .First(m => m.Name == nameof(EntityManager.GetComponentData) && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(Entity));

        static readonly MethodInfo k_GetBuffer = typeof(EntityManager).GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .First(m => m.Name == nameof(EntityManager.GetBuffer) && m.IsGenericMethodDefinition && m.GetParameters().Length == 2);

        // Buffer elements netcode.ghost get shows per buffer, without flooding the reply. ghost diff compares them all.
        const int k_MaxBufferElementsShown = 32;

        /// <summary>
        /// Reads a component's fields, or a buffer's length and its first <paramref name="maxBufferElements"/>
        /// elements' fields under [index] paths. With a <paramref name="layout"/> (the serialized type), only the
        /// fields it replicates are read. With <paramref name="readEnabled"/>, adds whether the component is enabled.
        /// </summary>
        static object ReadComponent(EntityManager em, Entity entity, ComponentType type, Type managedType, Type layout, int maxBufferElements, bool readEnabled = false)
        {
            var fields = new Dictionary<string, object>();
            if (readEnabled)
                fields["enabled"] = em.IsComponentEnabled(entity, type);
            if (type.IsBuffer)
            {
                var buffer = k_GetBuffer.MakeGenericMethod(managedType).Invoke(em, new object[] { entity, true });
                var length = (int)buffer.GetType().GetProperty("Length").GetValue(buffer);
                fields["length"] = length;
                var indexer = buffer.GetType().GetProperty("Item");
                var shown = Math.Min(length, maxBufferElements);
                for (var i = 0; i < shown; i++)
                    Flatten(em, indexer.GetValue(buffer, new object[] { i }), $"[{i}]", fields, 0, layout, true);
                if (shown < length)
                    fields["elements_shown"] = shown;
                return fields;
            }
            if (type.IsZeroSized)
                return fields;
            var value = k_GetComponentData.MakeGenericMethod(managedType).Invoke(em, new object[] { entity });
            Flatten(em, value, null, fields, 0, layout, true);
            return fields;
        }

        /// <summary>
        /// Flattens a struct into dotted field paths (Position.x) with numbers, bools, enums or strings. With a
        /// <paramref name="layout"/>, follows the serializer's rules instead of reading every public field: at the top
        /// level only [GhostField] fields are sent, and inside a sent struct every field is, except those marked
        /// [GhostField(SendData = false)]. Properties the source generator can serialize are read the same way.
        /// Values are still read from <paramref name="value"/>, by member name.
        /// An entity reference to a ghost is shown by ghost id and spawn tick, which match across worlds.
        /// </summary>
        static void Flatten(EntityManager em, object value, string prefix, Dictionary<string, object> into, int depth, Type layout = null, bool top = false)
        {
            var key = prefix ?? "value";
            switch (value)
            {
                case null:
                    into[key] = null;
                    return;
                case bool or string or char:
                    into[key] = value;
                    return;
                case float f:
                    into[key] = (double)f;
                    return;
                case Enum e:
                    into[key] = e.ToString();
                    return;
                case Entity entityValue:
                    into[key] = DescribeEntityReference(em, entityValue);
                    return;
                case NetworkTick tick:
                    into[key] = ToTick(tick);
                    return;
            }

            var type = value.GetType();
            if (type.IsPrimitive || value is decimal)
            {
                into[key] = value;
                return;
            }
            // FixedString and similar text types print themselves; their fields are raw bytes.
            if (type.Name.StartsWith("FixedString", StringComparison.Ordinal) || type.Name.StartsWith("FixedBytes", StringComparison.Ordinal))
            {
                into[key] = value.ToString();
                return;
            }
            if (layout != null && depth < 4)
            {
                // [GhostField] may be on a non-public field of the component; nested structs send their public fields.
                var flags = BindingFlags.Instance | BindingFlags.Public | (top ? BindingFlags.NonPublic : 0);
                foreach (var layoutField in layout.GetFields(flags))
                {
                    var ghostField = layoutField.GetCustomAttribute<GhostFieldAttribute>();
                    var sent = top ? ghostField is { SendData: true } : ghostField == null || ghostField.SendData;
                    var field = sent ? type.GetField(layoutField.Name, flags) : null;
                    if (field != null)
                        Flatten(em, field.GetValue(value), prefix == null ? field.Name : $"{prefix}.{field.Name}", into, depth + 1, layoutField.FieldType);
                }
                foreach (var layoutProperty in layout.GetProperties(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (!IsSerializableGhostProperty(layoutProperty) || layoutProperty.PropertyType == layout)
                        continue;
                    var ghostField = layoutProperty.GetCustomAttribute<GhostFieldAttribute>();
                    var sent = top ? ghostField is { SendData: true } : ghostField == null || ghostField.SendData;
                    var property = sent ? type.GetProperty(layoutProperty.Name, BindingFlags.Instance | BindingFlags.Public) : null;
                    if (property != null && property.GetIndexParameters().Length == 0)
                        Flatten(em, property.GetValue(value), prefix == null ? property.Name : $"{prefix}.{property.Name}", into, depth + 1, layoutProperty.PropertyType);
                }
                return;
            }
            var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public);
            if (fields.Length == 0 || depth >= 4)
            {
                into[key] = value.ToString();
                return;
            }
            foreach (var field in fields)
                Flatten(em, field.GetValue(value), prefix == null ? field.Name : $"{prefix}.{field.Name}", into, depth + 1);
        }

        // Netcode sends a ghost reference as its ghost id and spawn tick and resolves it to each world's own entity,
        // so the local index and version differ between worlds. Other entities keep their local handle.
        static string DescribeEntityReference(EntityManager em, Entity entity)
        {
            if (entity != Entity.Null && em.Exists(entity) && em.HasComponent<GhostInstance>(entity))
            {
                var instance = em.GetComponentData<GhostInstance>(entity);
                return $"ghost {instance.ghostId}, spawn tick {ToTick(instance.spawnTick)?.ToString() ?? "none"}";
            }
            return entity.ToString();
        }

        static Dictionary<string, object> FlattenState(GhostWorldState state)
        {
            var values = new Dictionary<string, object>();
            foreach (var (component, fields) in state.Components)
            {
                if (fields is not Dictionary<string, object> dictionary)
                    continue;
                foreach (var (field, value) in dictionary)
                    values[$"{component}.{field}"] = value;
            }
            return values;
        }

        static bool ValuesMatch(object server, object client, float tolerance, out double? delta)
        {
            delta = null;
            if (server == null || client == null)
                return server == client;
            if (IsNumber(server) && IsNumber(client))
            {
                var difference = Math.Abs(Convert.ToDouble(server) - Convert.ToDouble(client));
                delta = difference;
                return difference <= tolerance;
            }
            return server.Equals(client);
        }

        static bool IsNumber(object value) => value is double or float or int or uint or long or ulong or short or ushort or byte or sbyte;

        // ---- Audit ----

        /// <summary>
        /// Runs the ghost prefab inspector's checks over every ghost prefab: ghost authoring on the root only, owner
        /// predicted ghosts with an owner, a default mode the supported modes allow, a MaxSendRate the interpolation
        /// window can absorb, and GhostObject prefabs hosted with binary worlds.
        /// </summary>
        internal static GhostAuditResult AuditGhosts(string folder, int limit)
        {
            if (limit <= 0)
                throw new ArgumentException("limit must be greater than 0.");
            if (!string.IsNullOrEmpty(folder) && !AssetDatabase.IsValidFolder(folder))
                throw new ArgumentException($"'{folder}' is not a folder in the project. Pass a path such as Assets/Prefabs.");

            NetcodeConfig config = null;
            try
            {
                config = GetGlobalConfig();
            }
            catch (InvalidOperationException)
            {
                // Defaults are checked against when there is no config; the config checks report it.
            }
            var tickRate = config != null ? config.ClientServerTickRate : new ClientServerTickRate();
            tickRate.ResolveDefaults();
            var binaryWorlds = config != null && config.HostWorldModeSelection == NetcodeConfig.HostWorldMode.BinaryWorlds;

            var result = new GhostAuditResult();
            void Add(string severity, string code, string asset, string message)
            {
                if (severity == "error")
                    result.Errors++;
                else
                    result.Warnings++;
                if (result.Issues.Count < limit)
                    result.Issues.Add(new GhostAuditIssue { Severity = severity, Code = code, Prefab = asset, Message = message });
                else
                    result.Truncated = true;
            }

            var ghostScripts = GetGhostSettingsScriptPaths();
            var folders = string.IsNullOrEmpty(folder) ? null : new[] { folder };
            var ghostObjectPrefabs = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", folders))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!MayBeGhostPrefab(path, ghostScripts))
                    continue;
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (root == null)
                    continue;
                var all = root.GetComponentsInChildren<BaseGhostSettings>(true);
                if (all.Length == 0)
                    continue;
                result.PrefabsScanned++;

                var settings = root.GetComponent<BaseGhostSettings>();
                foreach (var nested in all.Where(s => s != settings))
                {
                    // A non-ghost prefab may hold nested ghost prefab instances; each bakes as its own ghost, and its
                    // own prefab asset is audited separately. Ghost authoring anywhere else below a root is invalid.
                    var parentGhost = nested.transform.parent != null ? nested.transform.parent.GetComponentInParent<BaseGhostSettings>(true) : null;
                    if (parentGhost == null && PrefabUtility.IsAnyPrefabInstanceRoot(nested.gameObject))
                        continue;
                    Add("error", "GHOST_NOT_ON_ROOT", path, $"'{nested.name}' has a {nested.GetType().Name}, which must only be on the root GameObject of a ghost prefab.");
                }
                if (settings == null)
                    continue;

                if (settings.DefaultGhostMode == GhostMode.OwnerPredicted && !settings.HasOwner)
                    Add("error", "OWNER_PREDICTED_WITHOUT_OWNER", path, "DefaultGhostMode is OwnerPredicted but HasOwner is off, so baking fails. Enable HasOwner (netcode set_ghost_config has_owner true), or use Predicted or Interpolated (netcode set_ghost_config default_ghost_mode).");
                if (!IsModeSupported(settings.DefaultGhostMode, settings.SupportedGhostModes))
                    Add("error", "DEFAULT_MODE_NOT_SUPPORTED", path, $"DefaultGhostMode {settings.DefaultGhostMode} is not in SupportedGhostModes {settings.SupportedGhostModes}.");

                if (GhostAuthoringComponentEditor.SendIntervalExceedsInterpolationBuffer(settings, config, in tickRate, out var interpolationWindow, out var delta))
                    Add("warning", "MAX_SEND_RATE_BELOW_INTERPOLATION", path, $"MaxSendRate {settings.MaxSendRate} sends it every {interpolationWindow + delta} ticks, {delta} more than the {interpolationWindow}-tick interpolation buffer, so it can't interpolate smoothly. Raise MaxSendRate or the interpolation buffer (netcode.config set client_tick_rate.interpolation_time_ms).");

                if (settings is GhostObject)
                    ghostObjectPrefabs.Add(path);
            }

            // One project-level warning rather than one per prefab: the setting is global.
            if (binaryWorlds && ghostObjectPrefabs.Count > 0)
            {
                var examples = string.Join(", ", ghostObjectPrefabs.Take(3)) + (ghostObjectPrefabs.Count > 3 ? ", …" : "");
                Add("warning", "GHOST_OBJECT_WITH_BINARY_WORLDS", null, $"{ghostObjectPrefabs.Count} GhostObject prefab(s) ({examples}), but the NetcodeConfig hosts with binary worlds. The single world host is the GameObject layer's supported mode; set it with netcode.config set host_world_mode_selection SingleWorld, unless these scenes host differently.");
            }
            return result;
        }
    }
}
