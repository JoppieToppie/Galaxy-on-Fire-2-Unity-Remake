using System;
using System.Collections.Generic;
using Unity.Netcode.Hybrid;
using Unity.Netcode.NetcodeTime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Unity.Netcode.Editor
{
    [CustomEditor(typeof(GhostAuthoringComponent))]
    [CanEditMultipleObjects]
    internal class GhostAuthoringComponentEditor : BaseGhostAuthoringComponentEditor<GhostAuthoringComponentEditor, GhostAuthoringComponent>
    {
        // TODO-next@domino after domino PRs: have a GhostObject version of this
        [MenuItem("Window/Multiplayer/Ghost Prefab List", priority = 3007)] // 3007 is the same as the playmode tools window, to stay in that same group
        internal static void ShowGhostPrefabListSearch()
        {
            // This search checks for all prefabs containing a GhostAuthoringComponent script and lists them with columns related to ghosts like importance, ghost mode and the such
            // Eventually with runtime GameObjects, this should also include those monobehaviours as well
            var query = AssetDatabase.LoadMainAssetAtPath("Packages/com.unity.netcode/Editor/SearchQueries/U6-GhostSearchQuery.asset");
            AssetDatabase.OpenAsset(query);
        }
    }

    internal abstract class BaseGhostAuthoringComponentEditor<TEditor, TGhostSetting> : UnityEditor.Editor where TEditor : BaseGhostAuthoringComponentEditor<TEditor, TGhostSetting> where TGhostSetting : BaseGhostSettings
    {
        SerializedProperty DefaultGhostMode;
        SerializedProperty SupportedGhostModes;
        SerializedProperty OptimizationMode;
        SerializedProperty HasOwner;
        SerializedProperty SupportAutoCommandTarget;
        SerializedProperty TrackInterpolationDelay;
        SerializedProperty GhostGroup;
        SerializedProperty UsePreSerialization;
        SerializedProperty Importance;
        SerializedProperty MaxSendRate;
        SerializedProperty SnapshotHistorySize;
        SerializedProperty FullTickSmoothing;
        SerializedProperty PredictedSpawnedGhostRollbackToSpawnTick;
        SerializedProperty RollbackPredictionOnStructuralChanges;
        SerializedProperty UseSingleBaseline;

        internal const string k_GhostGroupForcesDynamicMessage = "Ghost Group is enabled, so this ghost can't use Static optimization. Optimization Mode is treated as Dynamic.";
        internal const string k_StaticForcesSingleBaselineMessage = "Static optimization always serializes with a single baseline, so Use Single Baseline is treated as enabled.";

        internal static Color brokenColor = new Color(1f, 0.56f, 0.54f);
        internal static Color brokenColorUIToolkit = new Color(0.35f, 0.19f, 0.19f);
        internal static Color brokenColorUIToolkitText = new Color(0.9f, 0.64f, 0.61f);
        private static readonly GUILayoutOption s_HelperWidth = GUILayout.Width(180);

        static GUIStyle s_HelperBoxStyle;

        /// <summary>
        /// Box style for the inline Importance / MaxSendRate suggestion labels. The default box style renders black text
        /// that is unreadable on the dark skin (after a domain reload / project restart), so we override the text colour
        /// with the skin-aware label colour. The style is cached to avoid re-allocating it every OnGUI.
        /// </summary>
        static GUIStyle HelperBoxStyle
        {
            get
            {
                s_HelperBoxStyle ??= new GUIStyle(GUI.skin.box);
                s_HelperBoxStyle.normal.textColor = EditorStyles.label.normal.textColor;
                return s_HelperBoxStyle;
            }
        }

        /// <summary>Aligned with Netcode for GameObjects.</summary>
        public static Color netcodeColor => new Color(0.91f, 0.55f, 0.86f, 1f);

        /// <summary>
        /// Cached reference to the GhostObject that belongs to this inspector.
        /// Avoids an expensive GetComponent call.
        /// </summary>
        private GhostObject m_GhostObject;

        protected virtual void OnInit()
        {
            
        }

        void OnEnable()
        {
            var targetAsSetting = target as TGhostSetting;
            if (targetAsSetting != null)
            {
                m_GhostObject = targetAsSetting.gameObject.GetComponent<GhostObject>();
            }
            DefaultGhostMode = serializedObject.FindProperty(nameof(BaseGhostSettings.DefaultGhostMode));
            SupportedGhostModes = serializedObject.FindProperty(nameof(BaseGhostSettings.SupportedGhostModes));
            OptimizationMode = serializedObject.FindProperty(nameof(BaseGhostSettings.OptimizationMode));
            HasOwner = serializedObject.FindProperty(nameof(BaseGhostSettings.HasOwner));
            SupportAutoCommandTarget = serializedObject.FindProperty(nameof(BaseGhostSettings.SupportAutoCommandTarget));
            TrackInterpolationDelay = serializedObject.FindProperty(nameof(BaseGhostSettings.TrackInterpolationDelay));
            GhostGroup = serializedObject.FindProperty(nameof(BaseGhostSettings.GhostGroup));
            UsePreSerialization = serializedObject.FindProperty(nameof(BaseGhostSettings.UsePreSerialization));
            Importance = serializedObject.FindProperty(nameof(BaseGhostSettings.Importance));
            MaxSendRate = serializedObject.FindProperty(nameof(BaseGhostSettings.MaxSendRate));
            SnapshotHistorySize = serializedObject.FindProperty(nameof(BaseGhostSettings.SnapshotHistorySize));
            FullTickSmoothing = serializedObject.FindProperty(nameof(BaseGhostSettings.FullTickSmoothing));
            PredictedSpawnedGhostRollbackToSpawnTick = serializedObject.FindProperty(nameof(BaseGhostSettings.RollbackPredictedSpawnedGhostState));
            RollbackPredictionOnStructuralChanges = serializedObject.FindProperty(nameof(BaseGhostSettings.RollbackPredictionOnStructuralChanges));
            UseSingleBaseline = serializedObject.FindProperty(nameof(BaseGhostSettings.UseSingleBaseline));
            OnInit();
        }

        public override void OnInspectorGUI()
        {
            var globalConfig = NetcodeClientAndServerSettings.instance?.GlobalNetcodeConfig;
            var self = target as TGhostSetting;
            if (self == null)
            {
                return;
            }
            var go = self.gameObject;
            var isPrefabEditable = IsPrefabEditable(go);
            GUI.enabled = isPrefabEditable;

            var currentPrefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            var isViewingPrefab = PrefabUtility.IsPartOfPrefabAsset(go) || PrefabUtility.IsPartOfPrefabInstance(go) || (currentPrefabStage != null && currentPrefabStage.IsPartOfPrefabContents(go));
            if (isPrefabEditable)
            {
                foreach (var authoringError in GetAuthoringErrors(self, m_GhostObject))
                {
                    EditorGUILayout.HelpBox(authoringError, MessageType.Error);
                    GUI.enabled = false;
                }
            }

            var originalColor = GUI.color;
            GUI.color = originalColor;
            // Importance:
            {
                EditorGUILayout.BeginHorizontal();
                var importanceContent = new GUIContent(nameof(Importance), GetImportanceFieldTooltip());
                EditorGUILayout.PropertyField(Importance, importanceContent);
                var editorImportanceSuggestion = ImportanceInlineTooltip(self.Importance);
                importanceContent.text = editorImportanceSuggestion.Name;
                GUILayout.Box(importanceContent, HelperBoxStyle, s_HelperWidth);
                EditorGUILayout.EndHorizontal();
            }
            var tickRate = ResolveTickRate(globalConfig);
            // MaxSendRate:
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PropertyField(MaxSendRate);
                GUILayout.Box(new GUIContent(GetSendRateText(self.MaxSendRate, tickRate), MaxSendRate.tooltip), HelperBoxStyle, s_HelperWidth);
                EditorGUILayout.EndHorizontal();
            }

            // SnapshotHistorySize:
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PropertyField(SnapshotHistorySize);
                GUILayout.Box(new GUIContent(GetSnapshotHistoryText(self, tickRate), GetSnapshotHistoryTooltip(self, tickRate)), HelperBoxStyle, s_HelperWidth);
                EditorGUILayout.EndHorizontal();
            }

            var sendRateWarning = GetSendRateWarning(self, globalConfig);
            if (sendRateWarning != null)
                EditorGUILayout.HelpBox(sendRateWarning, MessageType.Warning);

            EditorGUILayout.PropertyField(SupportedGhostModes);

            var isOwnerPredictedError = DefaultGhostMode.enumValueIndex == (int) GhostMode.OwnerPredicted && !self.HasOwner;

            if (SupportedGhostModes.intValue == (int) GhostModeMask.All)
            {
                EditorGUILayout.PropertyField(DefaultGhostMode);

                // Selecting OwnerPredicted on a ghost without a GhostOwner will cause an exception during conversion - display an error for that case in the inspector
                if (isOwnerPredictedError)
                {
                    EditorGUILayout.HelpBox("Setting `Default Ghost Mode` to `Owner Predicted` is not valid unless the Ghost also supports being Owned by a player (via the `Ghost Owner Component`). Please resolve it one of the following ways.", MessageType.Error);
                    GUI.color = brokenColor;
                    if (GUILayout.Button("Enable Ownership via 'Has Owner'?")) HasOwner.boolValue = true;
                    if (GUILayout.Button("Set to `GhostMode.Interpolated`?")) DefaultGhostMode.enumValueIndex = (int) GhostMode.Interpolated;
                    if (GUILayout.Button("Set to `GhostMode.Predicted`?")) DefaultGhostMode.enumValueIndex = (int) GhostMode.Predicted;
                    GUI.color = originalColor;
                }
            }

            var canBeStaticOptimized = !self.GhostGroup; // TODO - Disable if any child ghost components exist.
            if (canBeStaticOptimized)
            {
                EditorGUILayout.PropertyField(OptimizationMode);
            }
            else
            {
                EditorGUILayout.HelpBox(k_GhostGroupForcesDynamicMessage, MessageType.Info);
                var wasEnabled = GUI.enabled;
                GUI.enabled = false;
                EditorGUILayout.PropertyField(OptimizationMode);
                GUI.enabled = wasEnabled;
            }

            if (self.OptimizationMode == GhostOptimizationMode.Static)
            {
                EditorGUILayout.HelpBox(k_StaticForcesSingleBaselineMessage, MessageType.Info);
                var wasEnabled = GUI.enabled;
                GUI.enabled = false;
                EditorGUILayout.Toggle(new GUIContent("Use Single Baseline", UseSingleBaseline.tooltip), true);
                GUI.enabled = wasEnabled;
            }
            else
            {
                UseSingleBaseline.boolValue = EditorGUILayout.Toggle(new GUIContent("Use Single Baseline", UseSingleBaseline.tooltip), UseSingleBaseline.boolValue);
            }

            EditorGUILayout.PropertyField(HasOwner);

            if (self.HasOwner)
            {
                EditorGUILayout.PropertyField(SupportAutoCommandTarget);
                EditorGUILayout.PropertyField(TrackInterpolationDelay);
            }
            EditorGUILayout.PropertyField(GhostGroup);
            EditorGUILayout.PropertyField(UsePreSerialization);

            if(self.SupportedGhostModes != GhostModeMask.Interpolated)
            {
                EditorGUILayout.PropertyField(PredictedSpawnedGhostRollbackToSpawnTick);
                EditorGUILayout.PropertyField(RollbackPredictionOnStructuralChanges);
            }

            var smoothingDisabledReason = GetFullTickSmoothingDisabledReason(self, globalConfig);
            if (smoothingDisabledReason == null)
                EditorGUILayout.PropertyField(FullTickSmoothing);
            else
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.PropertyField(FullTickSmoothing, new GUIContent(FullTickSmoothing.displayName, smoothingDisabledReason));
            }

            // Only re-bake when a setting's value actually changed (as it could be clamped).
            var targets = serializedObject.targetObjects;
            Span<int> settingsHashBefore = serializedObject.hasModifiedProperties ? stackalloc int[targets.Length] : default;
            if (settingsHashBefore != null)
            {
                for (var i = 0; i < targets.Length; i++)
                    settingsHashBefore[i] = ((TGhostSetting)targets[i]).GetHashCode();
            }

            if (serializedObject.ApplyModifiedProperties() && settingsHashBefore != null)
            {
                for (var i = 0; i < targets.Length; i++)
                {
                    var changedSelf = (TGhostSetting)targets[i];
                    if (changedSelf.GetHashCode() == settingsHashBefore[i])
                        continue;

                    OnSettingsChanged(changedSelf);
                }
            }

            if (isViewingPrefab && !go.GetComponent<GhostAuthoringInspectionComponent>())
            {
                EditorGUILayout.HelpBox("To modify this ghost's per-entity component meta-data, add a `Ghost Authoring Inspection Component` (a MonoBehaviour) to the relevant authoring GameObject. Inspecting children is supported by adding the Inspection component to the relevant child.", MessageType.Info);
            }
        }

        /// <summary>
        /// Whether an interpolated ghost is sent less often than the client's interpolation buffer covers, so it can't
        /// interpolate smoothly. <paramref name="delta"/> is the number of ticks by which the send interval is longer.
        /// </summary>
        /// <param name="tickRate">The config's tick rate with defaults resolved.</param>
        internal static bool SendIntervalExceedsInterpolationBuffer(BaseGhostSettings settings, NetcodeConfig config, in ClientServerTickRate tickRate, out int interpolationWindow, out int delta)
        {
            interpolationWindow = delta = 0;
            if (settings.SupportedGhostModes == GhostModeMask.Predicted)
                return false;
            var clientTickRate = config != null ? config.ClientTickRate : NetworkTimeSystem.DefaultClientTickRate;
            interpolationWindow = clientTickRate.CalculateInterpolationBufferTimeInTicks(in tickRate);
            delta = tickRate.CalculateNetworkSendIntervalOfGhostInTicks(settings.MaxSendRate) - interpolationWindow;
            return delta > 0;
        }

        // TODO - Add guard against nested Ghost prefabs as they're invalid (although a non-ghost prefab containing ghost nested prefabs is valid AFAIK).
        /// <summary>
        /// <para>Lots of valid and invalid ways to view a prefab. These API calls check to ensure we're either:</para>
        /// <para>- IN the prefabs own scene (thus it's editable).</para>
        /// <para>- Selecting the prefab in the PROJECT.</para>
        /// <para>- NOT selecting this prefab in a SCENE.</para>
        /// </summary>
        /// <remarks>Note that it is valid to add this Inspection onto a nested-prefab!</remarks>
        internal static bool IsPrefabEditable(GameObject go)
        {
            if (PrefabUtility.IsPartOfImmutablePrefab(go))
                return false;
            if (PrefabUtility.IsPartOfPrefabAsset(go))
                return true;
            return !PrefabUtility.IsPartOfPrefabInstance(go);
        }

        /// <summary>Returns every authoring problem of the ghost, or an empty list when there is none.</summary>
        internal static List<string> GetAuthoringErrors(TGhostSetting self, GhostObject ghostObject)
        {
            var errors = new List<string>();
            var componentName = ObjectNames.NicifyVariableName(self.GetType().Name);
            if (self.transform != self.transform.root)
                errors.Add($"The {componentName} must be on the root GameObject of a prefab. Move it to the root, or remove it.");
            if (GhostObject.IsUnsupportedSceneAuthoredGhost(self.gameObject, ghostObject))
                errors.Add($"'{self.gameObject.name}' isn't a recognized prefab, so its {componentName} isn't valid. Ghosts must be prefabs: make this GameObject an instance of a prefab asset.");
            return errors;
        }

        /// <summary>Re-bakes the inspection preview and records analytics after a ghost setting value changed.</summary>
        internal static void OnSettingsChanged(TGhostSetting changed)
        {
            GhostAuthoringInspectionComponent.forceBake = true;
            if (GhostComponentAnalytics.isBufferingEnabled)
                GhostComponentAnalytics.BufferConfigurationData(changed);
        }

        internal static ClientServerTickRate ResolveTickRate(NetcodeConfig globalConfig)
        {
            var tickRate = globalConfig != null ? globalConfig.ClientServerTickRate : new ClientServerTickRate();
            tickRate.ResolveDefaults();
            return tickRate;
        }

        internal static string GetSendRateText(byte maxSendRate, in ClientServerTickRate tickRate)
        {
            var sendInterval = tickRate.CalculateNetworkSendIntervalOfGhostInTicks(maxSendRate);
            return (sendInterval, maxSendRate != 0) switch
            {
                (_, false) => "Every Snapshot",
                (1, true) => "Every Snapshot",
                (2, true) => "Every Other Snapshot",
                (_, true) => $"Every {WithOrdinalSuffix(sendInterval)} Snapshot",
            } + $" @ {tickRate.NetworkTickRate}Hz";
        }

        internal static string GetSnapshotHistoryText(TGhostSetting self, in ClientServerTickRate tickRate)
        {
            var resolvedHistorySize = GhostSystemConstants.ResolveSnapshotHistorySize(self.SnapshotHistorySize);
            var recommendedHistorySize = GhostSystemConstants.CalculateRecommendedSnapshotHistorySize(self.MaxSendRate, tickRate);
            return $"Slots: {resolvedHistorySize}, Rec: {recommendedHistorySize}";
        }

        internal static string GetSnapshotHistoryTooltip(TGhostSetting self, in ClientServerTickRate tickRate)
        {
            var recommendedHistorySize = GhostSystemConstants.CalculateRecommendedSnapshotHistorySize(self.MaxSendRate, tickRate);
            return $"Minimum recommended: {recommendedHistorySize}, derived from your NetCodeConfig send/tick rates and a 350ms worst-case client RTT.\n\nNote: Aggressive — under packet loss, expect occasional packet saturation that may affect gameplay.";
        }

        /// <summary>Returns a warning when the ghost is sent less often than the interpolation buffer window, otherwise null.</summary>
        internal static string GetSendRateWarning(TGhostSetting self, NetcodeConfig globalConfig)
        {
            var tickRate = ResolveTickRate(globalConfig);
            if (!SendIntervalExceedsInterpolationBuffer(self, globalConfig, in tickRate, out var interpolationBufferWindowInTicks, out var delta))
                return null;
            var sendInterval = tickRate.CalculateNetworkSendIntervalOfGhostInTicks(self.MaxSendRate);
            var sendIntervalMs = Mathf.RoundToInt(sendInterval * 1000f / tickRate.NetworkTickRate);
            return $"With a Max Send Rate of {self.MaxSendRate}, this ghost is sent at most '{GetSendRateText(self.MaxSendRate, tickRate)}', i.e. every {sendIntervalMs}ms ({sendInterval} ticks). That's {delta} ticks longer than your interpolation buffer window of {interpolationBufferWindowInTicks} ticks, so the ghost can't interpolate smoothly. To fix: increase Max Send Rate, or increase the interpolation buffer window in your NetcodeConfig.";
        }

        /// <summary>Returns why FullTickSmoothing has no effect with the current project settings, or null when it applies.</summary>
        internal static string GetFullTickSmoothingDisabledReason(TGhostSetting self, NetcodeConfig globalConfig)
        {
            // single world hosts smooth every ghost, clients only smooth predicted ghosts when partial ticks are off. Disabled rather than hidden elsewhere, so the option doesn't come and go.
            var smoothsOnHost = globalConfig?.HostWorldModeSelection == NetcodeConfig.HostWorldMode.SingleWorld;
            var partialTickMode = globalConfig != null ? globalConfig.PartialTickModeSelection : NetcodeConfig.PartialTickMode.FullTicksOnly;
            var smoothsOnClient = self.SupportedGhostModes != GhostModeMask.Interpolated && partialTickMode == NetcodeConfig.PartialTickMode.FullTicksOnly;
            if (smoothsOnHost || smoothsOnClient)
                return null;
            return self.SupportedGhostModes == GhostModeMask.Interpolated
                ? "No effect: interpolated ghosts aren't smoothed by this, and the project doesn't use a single world host."
                : "No effect: partial ticks are enabled (NetcodeConfig > Partial Tick Mode Selection) and the project doesn't use a single world host.";
        }

        internal string GetImportanceFieldTooltip()
        {
            var suggestions = NetcodeClientAndServerSettings.instance.CurrentImportanceSuggestions;
            var s = Importance.tooltip;
            foreach (var eis in suggestions)
            {
                var value = eis.MaxValue == uint.MaxValue || eis.MaxValue == eis.MinValue || eis.MaxValue == 0
                    ? $"~{eis.MinValue}" :  $"{eis.MinValue} ~ {eis.MaxValue}";
                s += $"\n\n <b>{value}</b> for <b>{eis.Name}</b>\n<i>{eis.Tooltip}</i>";
            }
            return s;
        }

        internal static EditorImportanceSuggestion ImportanceInlineTooltip(long importance)
        {
            var suggestions = NetcodeClientAndServerSettings.instance.CurrentImportanceSuggestions;
            foreach (var eis in suggestions)
            {
                if (importance <= eis.MaxValue)
                {
                    return eis;
                }
            }
            return suggestions.Count == 0 ? default : suggestions[^1];
        }

        /// <summary>Adds the ordinal indicator/suffix to an integer.</summary>
        internal static string WithOrdinalSuffix(long number)
        {
            // Numbers in the teens always end with "th".
            if((number % 100 > 10 && number % 100 < 20))
                return number + "th";
            return (number % 10) switch
            {
                1 => number + "st",
                2 => number + "nd",
                3 => number + "rd",
                _ => number + "th",
            };
        }
    }
}
