using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Unity.Netcode.Editor.Cli
{
    static partial class NetcodeCliQueries
    {
        static readonly Regex k_GuidPattern = new("^[0-9a-fA-F]{32}$");

        internal static GhostListResult ListGhostPrefabs(string folder, string nameContains, int limit)
        {
            if (limit <= 0)
                throw new ArgumentException("limit must be greater than 0.");
            if (!string.IsNullOrEmpty(folder) && !AssetDatabase.IsValidFolder(folder))
                throw new ArgumentException($"'{folder}' is not a folder in the project. Pass a path such as Assets/Prefabs.");

            var result = new GhostListResult { Source = "assets", Prefabs = new List<GhostTypeSummary>() };
            var folders = string.IsNullOrEmpty(folder) ? null : new[] { folder };
            var ghostScripts = GetGhostSettingsScriptPaths();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", folders))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.IsNullOrEmpty(nameContains) && System.IO.Path.GetFileNameWithoutExtension(path).IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (!MayBeGhostPrefab(path, ghostScripts))
                    continue;
                var settings = LoadGhostSettings(path);
                if (settings == null)
                    continue;
                if (result.Prefabs.Count >= limit)
                {
                    result.Truncated = true;
                    break;
                }
                result.Prefabs.Add(new GhostTypeSummary
                {
                    Name = settings.gameObject.name,
                    GhostType = guid,
                    PrefabPath = path,
                    DefaultMode = settings.DefaultGhostMode.ToString(),
                    SupportedModes = settings.SupportedGhostModes.ToString(),
                    Importance = settings.Importance,
                });
            }
            return result;
        }

        internal static GhostConfigResult GetGhostConfig(string ghost, bool includeComponents)
        {
            var settings = ResolveGhostPrefab(ghost, out var path);
            var result = new GhostConfigResult
            {
                PrefabPath = path,
                GhostType = AssetDatabase.AssetPathToGUID(path),
                AuthoringType = settings.GetType().Name,
                InspectionOverrideCount = GhostAuthoringInspectionComponent.CollectAllComponentOverridesInInspectionComponents(settings, false).Count,
            };
            using (var serialized = new SerializedObject(settings))
            {
                foreach (var (name, property) in GhostSettingsFields(serialized))
                {
                    result.Fields[name] = ReadValue(property);
                    if (property.propertyType == SerializedPropertyType.Enum)
                        result.EnumValues[name] = property.enumNames.ToList();
                }
            }

            if (settings.DefaultGhostMode == GhostMode.OwnerPredicted && !settings.HasOwner)
                result.Warnings.Add("default_ghost_mode is OwnerPredicted but has_owner is false; baking this prefab fails.");
            if (!IsModeSupported(settings.DefaultGhostMode, settings.SupportedGhostModes))
                result.Warnings.Add($"default_ghost_mode {settings.DefaultGhostMode} is not in supported_ghost_modes {settings.SupportedGhostModes}.");

            if (includeComponents)
            {
                try
                {
                    var baked = BakeForInspection(settings);
                    result.Components = ReadReplicatedComponents(settings, baked);
                    result.Variants = ReadVariants(settings, baked);
                }
                catch (Exception e)
                {
                    result.ComponentsError = result.VariantsError = $"Baking the prefab to read its components and variants failed: {e.Message}";
                }
            }
            return result;
        }

        /// <summary>
        /// Sets one ghost authoring field (GhostAuthoringComponent or GhostObject) by its snake_case name from
        /// <see cref="GetGhostConfig"/>. Rejects combinations baking refuses; saves the prefab, undoably.
        /// </summary>
        internal static GhostConfigSetResult SetGhostConfig(string ghost, string field, string value, bool dryRun)
        {
            RequireEditMode("Ghost prefabs are baked when play mode starts, so this edit would not reach the running worlds.");
            if (string.IsNullOrWhiteSpace(field))
                throw new ArgumentException("Pass the field to set. List them with netcode get_ghost_config.");
            var settings = ResolveGhostPrefab(ghost, out var path);
            var name = field.Trim().ToLowerInvariant();
            using var serialized = new SerializedObject(settings);
            var fields = GhostSettingsFields(serialized).ToDictionary(f => f.Name, f => f.Property);
            if (!fields.TryGetValue(name, out var property))
            {
                var near = fields.Keys.Where(k => k.Contains(name) || name.Contains(k)).Take(8).ToList();
                throw new ArgumentException($"Unknown field '{field}' on a {settings.GetType().Name}.{(near.Count > 0 ? $" Did you mean: {string.Join(", ", near)}?" : "")} List them with netcode get_ghost_config.");
            }

            var result = new GhostConfigSetResult
            {
                PrefabPath = path,
                Field = name,
                Previous = ReadValue(property),
                DryRun = dryRun,
            };
            WriteValue(property, value, name);
            result.Value = ReadValue(property);

            // Check the settings as they would be after the change, with the rules baking enforces.
            var mode = fields.TryGetValue("default_ghost_mode", out var modeProperty) ? (GhostMode)modeProperty.intValue : settings.DefaultGhostMode;
            var supported = fields.TryGetValue("supported_ghost_modes", out var supportedProperty) ? (GhostModeMask)supportedProperty.intValue : settings.SupportedGhostModes;
            var hasOwner = fields.TryGetValue("has_owner", out var ownerProperty) ? ownerProperty.boolValue : settings.HasOwner;
            if (mode == GhostMode.OwnerPredicted && !hasOwner)
                throw new ArgumentException($"OwnerPredicted needs a GhostOwner, but has_owner is off on {path}. Set has_owner true first.");
            if (!IsModeSupported(mode, supported))
                throw new ArgumentException($"default_ghost_mode {mode} is not allowed by supported_ghost_modes {supported} on {path}. Change {(name == "default_ghost_mode" ? "supported_ghost_modes" : "default_ghost_mode")} first.");
            if (name == "importance" && property.longValue < 1)
                throw new ArgumentException("importance must be at least 1.");
            if (name == "default_ghost_mode" && mode == GhostMode.Interpolated && supported == GhostModeMask.All)
                result.Warnings.Add("Clients still switch to predicted if game code requests it (prediction switching); set supported_ghost_modes to Interpolated to rule that out.");
            if (name == "max_send_rate" || name == "supported_ghost_modes")
                result.Warnings.Add("Check the send rate against the interpolation buffer with netcode audit --scope ghosts.");

            if (Equals(result.Previous, result.Value))
            {
                result.Warnings.Add($"{name} is already {result.Value}; nothing changed.");
                return result;
            }
            if (dryRun)
                return result;

            Undo.IncrementCurrentGroup();
            serialized.ApplyModifiedProperties();
            Undo.SetCurrentGroupName($"Set Ghost {name}");
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings.gameObject);
            result.Applied = true;
            return result;
        }

        /// <summary>
        /// The components of a ghost prefab whose serialization variant can be chosen, as the ghost inspector
        /// (GhostAuthoringInspectionComponent) lists them: the variants available, the default and the one in use.
        /// </summary>
        static List<GhostVariantInfo> ReadVariants(BaseGhostSettings settings, BakedResult baked)
        {
            return BakedComponents(baked)
                .Where(c => HasSelectableVariants(c.Item))
                .Select(c => new GhostVariantInfo
                {
                    GameObject = HierarchyPath(settings.transform, c.GameObject.SourceGameObject.transform),
                    EntityIndex = c.Entity.EntityIndex,
                    Component = c.Item.managedType.FullName,
                    Current = c.Item.serializationStrategy.DisplayName.ToString(),
                    Default = c.Item.defaultSerializationStrategy.DisplayName.ToString(),
                    Available = c.Item.availableSerializationStrategies.Select(v => v.DisplayName.ToString()).ToList(),
                    Overridden = c.Item.HasPrefabOverride() && c.Item.GetPrefabOverride().IsVariantOverriden,
                })
                .ToList();
        }

        // Components the inspector offers a variant choice for, and that can be replicated in at least one variant.
        static bool HasSelectableVariants(BakedComponentItem item)
            => item.anyVariantIsSerialized && item.DoesAllowVariantModification && item.availableSerializationStrategies.Length > 1;

        /// <summary>
        /// Chooses the serialization variant of one component on a ghost prefab, as the variant dropdown of the
        /// ghost inspector does: saved as an override on the GameObject's GhostAuthoringInspectionComponent, which is
        /// added when missing. "default" removes the override. Undoable.
        /// </summary>
        internal static GhostVariantChangeResult SetGhostVariant(string ghost, string component, string variant, string gameObject, bool dryRun)
        {
            RequireEditMode("Ghost prefabs are baked when play mode starts, so this edit would not reach the running worlds.");
            if (string.IsNullOrWhiteSpace(component))
                throw new ArgumentException("Pass the component, e.g. LocalTransform. List the components with variants with netcode get_ghost_config.");
            if (string.IsNullOrWhiteSpace(variant))
                throw new ArgumentException("Pass the variant name from netcode get_ghost_config, or default.");

            var settings = ResolveGhostPrefab(ghost, out var path);
            var target = FindPrefabGameObject(settings, gameObject);
            var targetPath = HierarchyPath(settings.transform, target.transform);
            if (!BakeForInspection(settings).GameObjectResults.TryGetValue(target, out var goResult) || goResult.BakedEntities.Count == 0)
                throw new ArgumentException($"{targetPath} produced no ghost entity. GhostObject prefabs only have variants on their root.");

            var componentName = component.Trim();
            var item = goResult.BakedEntities
                .SelectMany(e => e.BakedComponents)
                .Where(i => string.Equals(i.managedType.Name, componentName, StringComparison.OrdinalIgnoreCase) || string.Equals(i.managedType.FullName, componentName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(i => i.EntityParent.EntityIndex)
                .FirstOrDefault();
            if (item == null)
            {
                var choices = goResult.BakedEntities.SelectMany(e => e.BakedComponents).Where(HasSelectableVariants).Select(i => i.managedType.Name).Distinct();
                throw new ArgumentException($"{targetPath} has no component '{component}'. Components with variants: {string.Join(", ", choices)}.");
            }
            if (!item.DoesAllowVariantModification)
                throw new ArgumentException($"{item.managedType.Name} doesn't allow variant overrides (it's an input component or marked [DontSupportPrefabOverrides]).");

            var reset = string.Equals(variant.Trim(), "default", StringComparison.OrdinalIgnoreCase);
            ComponentTypeSerializationStrategy chosen;
            if (reset)
            {
                chosen = item.defaultSerializationStrategy;
            }
            else
            {
                var key = NormalizeName(variant);
                var index = Array.FindIndex(item.availableSerializationStrategies, v => NormalizeName(v.DisplayName.ToString()) == key);
                if (index < 0)
                    throw new ArgumentException($"{item.managedType.Name} has no variant '{variant}'. Variants: {string.Join(", ", item.availableSerializationStrategies.Select(v => v.DisplayName.ToString()))}, or default.");
                chosen = item.availableSerializationStrategies[index];
            }

            var overridden = item.HasPrefabOverride() && item.GetPrefabOverride().IsVariantOverriden;
            var result = new GhostVariantChangeResult
            {
                PrefabPath = path,
                GameObject = targetPath,
                Component = item.managedType.FullName,
                Previous = item.serializationStrategy.DisplayName.ToString(),
                Variant = chosen.DisplayName.ToString(),
                Default = item.defaultSerializationStrategy.DisplayName.ToString(),
                DryRun = dryRun,
            };
            if (chosen.Hash == item.serializationStrategy.Hash && (!reset || !overridden))
            {
                result.Warnings.Add($"{item.managedType.Name} already uses {result.Variant}; nothing changed.");
                return result;
            }
            if (goResult.SourceInspection == null)
                result.Notes.Add($"Adds a GhostAuthoringInspectionComponent to {targetPath} to hold the override.");
            if (dryRun)
                return result;

            Undo.IncrementCurrentGroup();
            if (goResult.SourceInspection == null)
            {
                goResult.SourceInspection = Undo.AddComponent<GhostAuthoringInspectionComponent>(target);
                result.AddedInspectionComponent = true;
            }
            Undo.RecordObject(goResult.SourceInspection, $"Set Ghost Variant of {item.managedType.Name}");
            item.serializationStrategy = chosen;
            item.SaveVariant(false, allowSettingDefaultToRevertOverride: true);
            Undo.SetCurrentGroupName($"Set Ghost Variant of {item.managedType.Name} to {result.Variant}");
            EditorUtility.SetDirty(goResult.SourceInspection);
            AssetDatabase.SaveAssetIfDirty(settings.gameObject);
            result.Applied = true;
            return result;
        }

        // The ghost inspector's bake: every GameObject's entities and components, with their variants resolved.
        static BakedResult BakeForInspection(BaseGhostSettings settings)
        {
            if (settings is GhostObject && EditorApplication.isPlaying)
                throw new NotSupportedException("GhostObject prefabs are registered into the running worlds in play mode. Exit play mode (editor.playmode stop) to read their components and variants, or use netcode list_ghosts for the running ghost types.");
            return new EntityPrefabComponentsPreview().BakeEntireNetcodePrefab(settings, null)
                ?? throw new InvalidOperationException("The bake produced no result. Check the Console for baking errors.");
        }

        // Editable ghost authoring fields by snake_case name, as get_ghost_config reports and set_ghost_config takes.
        static IEnumerable<(string Name, SerializedProperty Property)> GhostSettingsFields(SerializedObject serialized)
            => ConfigFields(serialized).Where(f => f.Name != "prefab_id");

        /// <summary>The prefab's root (null, empty or its name), a child by path from the root, or a uniquely named child.</summary>
        static GameObject FindPrefabGameObject(BaseGhostSettings settings, string name)
        {
            var root = settings.transform;
            if (string.IsNullOrWhiteSpace(name) || string.Equals(name.Trim(), root.name, StringComparison.OrdinalIgnoreCase))
                return root.gameObject;
            var trimmed = name.Trim().Trim('/');
            if (trimmed.StartsWith(root.name + "/", StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed.Substring(root.name.Length + 1);
            var byPath = root.Find(trimmed);
            if (byPath != null)
                return byPath.gameObject;
            var all = root.GetComponentsInChildren<Transform>(true).Where(t => t != root).ToList();
            var matches = all.Where(t => string.Equals(t.name, trimmed, StringComparison.OrdinalIgnoreCase)).ToList();
            return matches.Count switch
            {
                1 => matches[0].gameObject,
                0 => throw new ArgumentException($"No GameObject '{name}' in {root.name}. GameObjects: {string.Join(", ", all.Take(20).Select(t => HierarchyPath(root, t)))}."),
                _ => throw new ArgumentException($"Several GameObjects are named '{name}': {string.Join(", ", matches.Select(t => HierarchyPath(root, t)))}. Pass the path instead."),
            };
        }

        static string HierarchyPath(Transform root, Transform transform)
        {
            var names = new List<string>();
            for (var current = transform; current != null && current != root; current = current.parent)
                names.Insert(0, current.name);
            names.Insert(0, root.name);
            return string.Join("/", names);
        }

        static string NormalizeName(string text) => new string(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        static void RequireEditMode(string reason)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException($"{reason} Exit play mode (editor.playmode stop) and retry.");
        }

        // Script assets of every ghost authoring type (GhostAuthoringComponent and other BaseGhostSettings).
        static HashSet<string> GetGhostSettingsScriptPaths()
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var script in MonoImporter.GetAllRuntimeMonoScripts())
            {
                var type = script != null ? script.GetClass() : null;
                if (type != null && typeof(BaseGhostSettings).IsAssignableFrom(type))
                    paths.Add(AssetDatabase.GetAssetPath(script));
            }
            return paths;
        }

        /// <summary>
        /// Checks a prefab's direct dependencies before loading it, since loading every prefab in a large project
        /// also loads its meshes and textures. A ghost prefab depends on its ghost authoring script; a prefab
        /// variant of a ghost depends on its base prefab instead, so any prefab dependency still gets loaded.
        /// </summary>
        static bool MayBeGhostPrefab(string path, HashSet<string> ghostScripts)
        {
            foreach (var dependency in AssetDatabase.GetDependencies(path, false))
            {
                if (ghostScripts.Contains(dependency) || dependency.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static bool IsModeSupported(GhostMode mode, GhostModeMask supported) => mode switch
        {
            GhostMode.Interpolated => (supported & GhostModeMask.Interpolated) != 0,
            _ => (supported & GhostModeMask.Predicted) != 0,
        };

        static BaseGhostSettings LoadGhostSettings(string path)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            return root != null ? root.GetComponent<BaseGhostSettings>() : null;
        }

        /// <summary>Accepts a prefab asset path, the prefab's GUID (which is also its ghost type), or a prefab name.</summary>
        internal static BaseGhostSettings ResolveGhostPrefab(string ghost, out string path)
        {
            if (string.IsNullOrWhiteSpace(ghost))
                throw new ArgumentException("Pass the ghost as a prefab path, prefab GUID or prefab name. Run netcode list_ghosts to find one.");

            ghost = ghost.Trim();
            if (ghost.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                path = ghost;
            else if (k_GuidPattern.IsMatch(ghost))
                path = AssetDatabase.GUIDToAssetPath(ghost);
            else
                path = FindGhostPrefabByName(ghost);

            if (string.IsNullOrEmpty(path) || AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
                throw new ArgumentException($"No prefab found for '{ghost}'. Run netcode list_ghosts to find ghost prefabs.");
            var settings = LoadGhostSettings(path);
            if (settings == null)
                throw new ArgumentException($"{path} is not a ghost: its root has no GhostAuthoringComponent or GhostObject.");
            return settings;
        }

        static string FindGhostPrefabByName(string name)
        {
            var matches = AssetDatabase.FindAssets($"{name} t:Prefab")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => string.Equals(System.IO.Path.GetFileNameWithoutExtension(p), name, StringComparison.OrdinalIgnoreCase))
                .Where(p => LoadGhostSettings(p) != null)
                .ToList();
            return matches.Count switch
            {
                0 => null,
                1 => matches[0],
                _ => throw new ArgumentException($"Several ghost prefabs are named '{name}': {string.Join(", ", matches)}. Pass the path instead."),
            };
        }

        /// <summary>
        /// The replicated components of a baked ghost prefab, with the variant each is serialized with as the ghost
        /// inspector resolves it, so default variants (e.g. the transform variant that replicates LocalTransform)
        /// report the fields that are actually sent.
        /// </summary>
        static List<GhostComponentInfo> ReadReplicatedComponents(BaseGhostSettings settings, BakedResult baked)
        {
            var components = new List<GhostComponentInfo>();
            foreach (var (goResult, entity, item) in BakedComponents(baked))
            {
                // Only report what is replicated; the bake also lists every non-serialized component.
                var strategy = item.serializationStrategy;
                if (item.managedType == null || strategy.IsSerialized == 0 || item.PrefabType == GhostPrefabType.None)
                    continue;
                var component = new GhostComponentInfo
                {
                    Component = item.managedType.FullName,
                    GameObject = HierarchyPath(settings.transform, goResult.SourceGameObject.transform),
                    EntityIndex = entity.EntityIndex,
                    PrefabType = item.PrefabType.ToString(),
                    SendType = item.SendTypeOptimization.ToString(),
                };
                var serializedType = item.managedType;
                if (strategy.IsDefaultSerializer == 0)
                {
                    // The strategy's display name is a FixedString64Bytes and can be cut short; prefer
                    // the variant type's own name when the type is found.
                    serializedType = FindVariantType(item.managedType, strategy.Hash, strategy.DisplayName.ToString(), out var variantName);
                    component.Variant = variantName;
                }
                if (serializedType != null)
                    component.Fields = ReadGhostFields(serializedType);
                components.Add(component);
            }
            return components;
        }

        static IEnumerable<(BakedGameObjectResult GameObject, BakedEntityResult Entity, BakedComponentItem Item)> BakedComponents(BakedResult baked)
            => baked.GameObjectResults.Values.SelectMany(go => go.BakedEntities.SelectMany(entity => entity.BakedComponents.Select(item => (go, entity, item))));

        /// <summary>
        /// Finds the [GhostComponentVariation] struct behind a baked variant hash. Matches on the hash first, which is
        /// exact; falls back to the strategy's display name for variants whose hash this can't reproduce. Returns
        /// null rather than guessing, in which case the variant's fields are not reported.
        /// </summary>
        internal static Type FindVariantType(Type componentType, ulong variantHash, string strategyDisplayName, out string variantName)
        {
            variantName = strategyDisplayName;
            var component = ComponentType.ReadWrite(componentType);
            Type nameMatch = null;
            foreach (var type in TypeCache.GetTypesWithAttribute<GhostComponentVariationAttribute>())
            {
                var attribute = type.GetCustomAttribute<GhostComponentVariationAttribute>();
                if (attribute?.ComponentType != componentType)
                    continue;
                if (GhostVariantsUtility.UncheckedVariantHashNBC(type, component) == variantHash)
                {
                    variantName = attribute.DisplayName ?? type.Name;
                    return type;
                }
                if (attribute.DisplayName == strategyDisplayName || type.FullName == strategyDisplayName || type.Name == strategyDisplayName)
                    nameMatch = type;
            }
            return nameMatch;
        }

        static List<GhostFieldInfo> ReadGhostFields(Type type)
        {
            var fields = new List<GhostFieldInfo>();
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var attribute = field.GetCustomAttribute<GhostFieldAttribute>();
                if (attribute == null)
                    continue;
                fields.Add(new GhostFieldInfo
                {
                    Field = field.Name,
                    Quantization = attribute.Quantization,
                    Smoothing = attribute.Smoothing.ToString(),
                    Composite = attribute.Composite,
                    SendData = attribute.SendData,
                    MaxSmoothingDistance = attribute.MaxSmoothingDistance,
                });
            }
            foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                var attribute = property.GetCustomAttribute<GhostFieldAttribute>();
                if (attribute == null || !IsSerializableGhostProperty(property))
                    continue;
                fields.Add(new GhostFieldInfo
                {
                    Field = property.Name,
                    Quantization = attribute.Quantization,
                    Smoothing = attribute.Smoothing.ToString(),
                    Composite = attribute.Composite,
                    SendData = attribute.SendData,
                    MaxSmoothingDistance = attribute.MaxSmoothingDistance,
                });
            }
            return fields;
        }

        // The source generator's rule for the properties it serializes: a public getter and setter, no index, and a
        // primitive or enum, or one of the struct types it has a template for. float3 and float4 swizzles never are.
        internal static bool IsSerializableGhostProperty(PropertyInfo property)
        {
            if (property.GetIndexParameters().Length > 0 || property.DeclaringType == typeof(float3) || property.DeclaringType == typeof(float4))
                return false;
            if (property.GetMethod is not { IsPublic: true, IsStatic: false } || property.SetMethod is not { IsPublic: true, IsStatic: false })
                return false;
            var type = property.PropertyType;
            return type.IsPrimitive || type.IsEnum
                || type == typeof(NetworkTick) || type == typeof(float2) || type == typeof(float3) || type == typeof(float4) || type == typeof(quaternion);
        }
    }
}
