using System;
using System.Collections.Generic;
using Unity.Netcode.Hybrid;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unity.Netcode.Editor
{
    /// <summary>Builds the grouped UI Toolkit inspector of <see cref="GhostObject"/>.</summary>
    class GhostObjectInspector
    {
        // Values are the button indices in the Predict group.
        internal enum PredictionOption
        {
            OnDemand,
            Always,
            OnlyOnOwner,
        }

        internal const string k_GeneralSectionName = "ghost-object-general";
        internal const string k_PredictionSectionName = "ghost-object-prediction";
        internal const string k_OptimizationSectionName = "ghost-object-optimization";
        internal const string k_AdvancedSectionName = "ghost-object-advanced";
        internal const string k_ImportanceDropdownName = "ghost-object-importance";
        internal const string k_SendRateDropdownName = "ghost-object-send-rate";
        internal const string k_EnablePredictionToggleName = "ghost-object-enable-prediction";
        internal const string k_PredictionOptionGroupName = "ghost-object-prediction-option";
        internal const string k_StartAsDropdownName = "ghost-object-start-as";
        internal const string k_RollbackPredictionLabelName = "ghost-object-rollback-prediction";
        internal const string k_UseSingleBaselineToggleName = "ghost-object-use-single-baseline";
        internal const string k_CustomizeSerializationToggleName = "ghost-object-customize-serialization";
        internal const string k_RigidbodyReplicationToggleName = "ghost-object-rigidbody-replication";
        internal const string k_ScoreSliderName = "ghost-object-score";
        internal const string k_FrequencySliderName = "ghost-object-frequency";
        internal const string k_SendRateWarningName = "ghost-object-send-rate-warning";
        internal const string k_OwnerPredictedErrorName = "ghost-object-owner-predicted-error";
        internal const string k_GhostGroupInfoName = "ghost-object-ghost-group-info";
        internal const string k_StaticOptimizationInfoName = "ghost-object-static-info";
        internal const string k_NeedsHasOwnerReason = "Only available when Has Owner is enabled. Enable it in the General section.";
        const int k_PredictionOptionCount = 3;
        const string k_OnDemandTooltip = "This object can switch between predicted and not predicted while the game is running. Choose how it starts in Start as, and use code to switch later.";
        const string k_AlwaysTooltip = "Predicts this ghost on every client. It can't switch to interpolated at runtime.";
        const string k_OnlyOnOwnerTooltip = "Predicts this ghost on the owning client and interpolates it on all others. The prediction follows the owner at runtime.";
        internal const string k_EnablePredictionTooltip = "Lets clients predict this ghost. When off, the ghost is always interpolated.";
        const string k_StartAsTooltip = "How this object behaves when it first appears. Your code can switch it later.";

        const string k_StyleSheetPath = "Packages/com.unity.netcode/Editor/GameObjectBridge/GhostObjectEditor.uss";
        const string k_UssClassName = "ghost-object-inspector";
        const string k_SectionUssClassName = k_UssClassName + "__section";
        const string k_FieldRowUssClassName = k_UssClassName + "__field-row";
        const string k_SuffixLabelUssClassName = k_UssClassName + "__suffix-label";
        const string k_IndentUssClassName = k_UssClassName + "__indent";
        const string k_NestedIndentUssClassName = k_UssClassName + "__indent--nested";
        const string k_PredictionOptionUssClassName = k_UssClassName + "__prediction-option";
        const long k_GlobalConfigPollIntervalMs = 500;

        readonly GhostObjectEditor m_Editor;
        readonly SerializedObject m_SerializedObject;
        readonly GhostObject m_Ghost;
        readonly List<Action> m_Refreshers = new List<Action>();
        readonly List<int> m_ImportancePresets = new List<int>();
        readonly List<int> m_SendRatePresets = new List<int>();
        readonly Dictionary<VisualElement, string> m_DisabledReasons = new Dictionary<VisualElement, string>();
        int[] m_SettingsHashes;
        VisualElement m_Root;
        VisualElement m_ConfigTracker;
        NetcodeConfig m_TrackedConfig;

        GhostObjectInspector(GhostObjectEditor editor)
        {
            m_Editor = editor;
            m_SerializedObject = editor.serializedObject;
            m_Ghost = (GhostObject)editor.target;
        }

        static NetcodeConfig globalConfig => NetcodeClientAndServerSettings.instance?.GlobalNetcodeConfig;

        internal static VisualElement Create(GhostObjectEditor editor) => new GhostObjectInspector(editor).CreateRoot();

        static Foldout CreateSection(string title, string name, bool expanded)
        {
            var foldout = new Foldout { text = title, name = name, value = expanded, viewDataKey = name };
            foldout.AddToClassList(k_SectionUssClassName);
            return foldout;
        }

        static VisualElement CreateExpandableField(VisualElement header, VisualElement details)
        {
            var expandable = new ExpandableField(header, header.name + "-expandable");
            expandable.Add(details);
            return expandable;
        }

        static string GetBackingFieldName(string propertyName) => $"<{propertyName}>k__BackingField";

        static void SetHelpBox(HelpBox helpBox, string message)
        {
            SetDisplayed(helpBox, message != null);
            if (message != null)
                helpBox.text = message;
        }

        static void SetDisplayed(VisualElement element, bool displayed)
        {
            element.style.display = displayed ? DisplayStyle.Flex : DisplayStyle.None;
        }


        static HelpBox CreateActionHelpBox(string message, HelpBoxMessageType messageType, string name, params Button[] buttons)
        {
            var helpBox = new HelpBox(message, messageType) { name = name };
            var bottomContainer = helpBox.Q(className: HelpBox.bottomContainerUssClassName);
            foreach (var button in buttons)
            {
                button.AddToClassList(HelpBox.buttonUssClassName);
                bottomContainer.Add(button);
            }
            return helpBox;
        }

        internal static PredictionOption GetPredictionOption(GhostModeMask supportedGhostModes, GhostMode defaultGhostMode)
        {
            if (supportedGhostModes == GhostModeMask.Predicted)
                return PredictionOption.Always;
            if (supportedGhostModes == GhostModeMask.All && defaultGhostMode == GhostMode.OwnerPredicted)
                return PredictionOption.OnlyOnOwner;
            return PredictionOption.OnDemand;
        }

        static ToggleButtonGroupState CreatePredictionOptionState(PredictionOption option)
        {
            var state = new ToggleButtonGroupState(0, k_PredictionOptionCount);
            state[(int)option] = true;
            return state;
        }

        static PredictionOption GetSelectedPredictionOption(ToggleButtonGroupState state)
        {
            for (var i = 0; i < state.length; i++)
            {
                if (state[i])
                    return (PredictionOption)i;
            }
            return PredictionOption.OnDemand;
        }

        PropertyField CreatePropertyField(string propertyPath, string label = null) => new PropertyField(FindProperty(propertyPath), label);

        SerializedProperty FindProperty(string propertyPath) => m_SerializedObject.FindProperty(propertyPath);

        void WritePreset(SerializedProperty property, List<int> presets, int index)
        {
            if (index < 0 || index >= presets.Count)
                return;
            WriteProperty(property, p => p.intValue = presets[index]);
        }

        void WriteProperty(SerializedProperty property, Action<SerializedProperty> write) => WriteProperties(() => write(property));

        void WriteProperties(Action write)
        {
            m_SerializedObject.Update();
            write();
            m_SerializedObject.ApplyModifiedProperties();
        }

        bool HasMixedPrediction()
        {
            var firstIsPredictable = ((GhostObject)m_Editor.targets[0]).SupportedGhostModes != GhostModeMask.Interpolated;
            foreach (var target in m_Editor.targets)
            {
                if ((((GhostObject)target).SupportedGhostModes != GhostModeMask.Interpolated) != firstIsPredictable)
                    return true;
            }
            return false;
        }

        bool TryGetSharedPredictionOption(out PredictionOption option)
        {
            option = PredictionOption.OnDemand;
            for (var i = 0; i < m_Editor.targets.Length; i++)
            {
                var ghost = (GhostObject)m_Editor.targets[i];
                var targetOption = GetPredictionOption(ghost.SupportedGhostModes, ghost.DefaultGhostMode);
                if (i == 0)
                    option = targetOption;
                else if (targetOption != option)
                    return false;
            }
            return true;
        }

        // A multi-target SerializedProperty reads only the first target, so each ghost is checked on its own.
        void ResetOwnerPredictedDefaults()
        {
            foreach (var target in m_Editor.targets)
            {
                var serializedTarget = new SerializedObject(target);
                var defaultGhostMode = serializedTarget.FindProperty(nameof(BaseGhostSettings.DefaultGhostMode));
                if (defaultGhostMode.enumValueIndex != (int)GhostMode.OwnerPredicted)
                    continue;
                defaultGhostMode.enumValueIndex = (int)GhostMode.Interpolated;
                serializedTarget.ApplyModifiedProperties();
            }
            m_SerializedObject.Update();
        }

        void SetDisabledReason(VisualElement element, string disabledReason)
        {
            element.SetEnabled(disabledReason == null);
            m_DisabledReasons[element] = disabledReason;
        }

        // Replaces the innermost-wins default: a disabled reason beats the description, and a cut-off label adds its full name.
        void OnTooltip(TooltipEvent evt)
        {
            string disabledReason = null;
            string description = null;
            VisualElement field = null;
            for (var element = evt.target as VisualElement; element != null; element = element.hierarchy.parent)
            {
                if (disabledReason == null && m_DisabledReasons.TryGetValue(element, out var reason))
                    disabledReason = reason;
                if (description == null && !string.IsNullOrEmpty(element.tooltip) && !element.ClassListContains(BaseField<bool>.labelUssClassName))
                    description = element.tooltip;
                if (field == null && element.ClassListContains(BaseField<bool>.ussClassName))
                    field = element;
            }

            var label = field?.Q<Label>(className: BaseField<bool>.labelUssClassName);
            var fullName = evt.target is Button { isElided: true } button ? button.text : label != null && label.isElided ? label.text : null;
            var text = string.IsNullOrEmpty(description) ? disabledReason : disabledReason == null ? description : description + "\n\n" + disabledReason;
            if (fullName == null && disabledReason == null)
                return;

            evt.tooltip = string.IsNullOrEmpty(text) ? fullName : fullName == null ? text : fullName + "\n" + text;
            evt.rect = (field ?? (VisualElement)evt.target).worldBound;
            evt.StopImmediatePropagation();
        }

        VisualElement CreateRoot()
        {
            var root = new VisualElement();
            root.AddToClassList(k_UssClassName);
            root.RegisterCallback<TooltipEvent>(OnTooltip, TrickleDown.TrickleDown);
            var styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(k_StyleSheetPath);
            if (styleSheet != null)
                root.styleSheets.Add(styleSheet);

            var isPrefabEditable = GhostObjectEditor.IsPrefabEditable(m_Ghost.gameObject);
            var authoringErrors = isPrefabEditable ? GhostObjectEditor.GetAuthoringErrors(m_Ghost, m_Ghost) : new List<string>();
            foreach (var authoringError in authoringErrors)
                root.Add(new HelpBox(authoringError, HelpBoxMessageType.Error));

            var content = new VisualElement();
            content.SetEnabled(AreAllTargetsEditable() && authoringErrors.Count == 0);
            content.Add(CreateGeneralSection());
            content.Add(CreatePredictionSection());
            content.Add(CreateOptimizationSection());
            content.Add(CreateAdvancedSection());
            root.Add(content);

            m_SettingsHashes = new int[m_Editor.targets.Length];
            for (var i = 0; i < m_SettingsHashes.Length; i++)
                m_SettingsHashes[i] = m_Editor.targets[i].GetHashCode();
            root.TrackSerializedObjectValue(m_SerializedObject, _ => OnSerializedObjectChanged());
            m_Root = root;
            TrackProjectSettings();
            Refresh();
            return root;
        }

        void TrackProjectSettings()
        {
            var settingsTracker = new VisualElement();
            m_Root.Add(settingsTracker);
            var settings = NetcodeClientAndServerSettings.instance;
            if (settings != null)
                settingsTracker.TrackSerializedObjectValue(new SerializedObject(settings), _ => Refresh());

            // The Project Settings window assigns GlobalNetcodeConfig directly, so a swap is only visible by polling.
            m_Root.schedule.Execute(() =>
            {
                if (globalConfig == m_TrackedConfig)
                    return;
                TrackGlobalConfig();
                Refresh();
            }).Every(k_GlobalConfigPollIntervalMs);
            TrackGlobalConfig();
        }

        void TrackGlobalConfig()
        {
            m_ConfigTracker?.RemoveFromHierarchy();
            m_TrackedConfig = globalConfig;
            m_ConfigTracker = new VisualElement();
            m_Root.Add(m_ConfigTracker);
            if (m_TrackedConfig != null)
                m_ConfigTracker.TrackSerializedObjectValue(new SerializedObject(m_TrackedConfig), _ => Refresh());
        }

        void OnSerializedObjectChanged()
        {
            for (var i = 0; i < m_SettingsHashes.Length; i++)
            {
                var ghost = (GhostObject)m_Editor.targets[i];
                var hash = ghost.GetHashCode();
                if (hash == m_SettingsHashes[i])
                    continue;
                m_SettingsHashes[i] = hash;
                GhostObjectEditor.OnSettingsChanged(ghost);
            }
            Refresh();
        }

        void Refresh()
        {
            m_SerializedObject.UpdateIfRequiredOrScript();
            foreach (var refresh in m_Refreshers)
                refresh();
        }

        bool AreAllTargetsEditable()
        {
            foreach (var t in m_Editor.targets)
            {
                var ghost = (GhostObject)t;
                if (!GhostObjectEditor.IsPrefabEditable(ghost.gameObject) || GhostObject.IsUnsupportedSceneAuthoredGhost(ghost.gameObject, ghost))
                    return false;
            }
            return true;
        }

        VisualElement CreateGeneralSection()
        {
            var section = CreateSection("General", k_GeneralSectionName, true);
            section.Add(CreateImportanceField());
            section.Add(CreateSendRateField());
            section.Add(CreatePropertyField(nameof(BaseGhostSettings.HasOwner)));
            section.Add(CreatePropertyField(GetBackingFieldName(nameof(GhostObject.ParentReplication))));
            if (AnyTargetHasRigidbody())
                section.Add(CreateRigidbodyReplicationToggle());

            var sendRateWarning = new HelpBox(string.Empty, HelpBoxMessageType.Warning) { name = k_SendRateWarningName };
            section.Add(sendRateWarning);
            m_Refreshers.Add(() => SetHelpBox(sendRateWarning, GhostObjectEditor.GetSendRateWarning(m_Ghost, globalConfig)));
            return section;
        }

        VisualElement CreateImportanceField()
        {
            var property = FindProperty(nameof(BaseGhostSettings.Importance));
            var dropdown = new DropdownField("Importance") { name = k_ImportanceDropdownName };
            dropdown.AddToClassList(DropdownField.alignedFieldUssClassName);
            dropdown.RegisterValueChangedCallback(_ => WritePreset(property, m_ImportancePresets, dropdown.index));
            m_Refreshers.Add(() =>
            {
                dropdown.choices = GhostObjectInspectorPresets.BuildImportanceChoices(m_ImportancePresets);
                dropdown.tooltip = m_Editor.GetImportanceFieldTooltip();
                dropdown.showMixedValue = property.hasMultipleDifferentValues;
                dropdown.SetValueWithoutNotify(GhostObjectInspectorPresets.FormatImportance(GhostObjectEditor.ImportanceInlineTooltip(property.intValue).Name, property.intValue));
            });

            var score = CreateScoreSliderWithInput("Score", k_ScoreSliderName, property);
            return CreateExpandableField(dropdown, score);
        }

        VisualElement CreateSendRateField()
        {
            var property = FindProperty(nameof(BaseGhostSettings.MaxSendRate));
            var dropdown = new DropdownField("Max Send Rate") { name = k_SendRateDropdownName, tooltip = property.tooltip };
            dropdown.AddToClassList(DropdownField.alignedFieldUssClassName);
            dropdown.RegisterValueChangedCallback(_ => WritePreset(property, m_SendRatePresets, dropdown.index));
            m_Refreshers.Add(() =>
            {
                var tickRate = GhostObjectEditor.ResolveTickRate(globalConfig);
                dropdown.choices = GhostObjectInspectorPresets.BuildSendRateChoices(tickRate, m_SendRatePresets);
                dropdown.showMixedValue = property.hasMultipleDifferentValues;
                dropdown.SetValueWithoutNotify(GhostObjectEditor.GetSendRateText((byte)property.intValue, tickRate));
            });

            var frequency = CreateFrequencySliderWithInput("Frequency (Hz)", k_FrequencySliderName, property);
            return CreateExpandableField(dropdown, frequency);
        }

        VisualElement CreatePredictionSection()
        {
            var section = CreateSection("Prediction and Interpolation", k_PredictionSectionName, false);
            var supportedGhostModes = FindProperty(nameof(BaseGhostSettings.SupportedGhostModes));
            var defaultGhostMode = FindProperty(nameof(BaseGhostSettings.DefaultGhostMode));
            var hasOwner = FindProperty(nameof(BaseGhostSettings.HasOwner));

            var enablePrediction = new Toggle("Enable Prediction") { name = k_EnablePredictionToggleName, tooltip = k_EnablePredictionTooltip };
            enablePrediction.AddToClassList(Toggle.alignedFieldUssClassName);
            enablePrediction.RegisterValueChangedCallback(evt =>
                WriteProperty(supportedGhostModes, p => p.intValue = (int)(evt.newValue ? GhostModeMask.All : GhostModeMask.Interpolated)));
            section.Add(enablePrediction);

            var predictionOption = new ToggleButtonGroup("Predict") { name = k_PredictionOptionGroupName, allowEmptySelection = false };
            predictionOption.AddToClassList(ToggleButtonGroup.alignedFieldUssClassName);
            predictionOption.AddToClassList(k_IndentUssClassName);
            predictionOption.AddToClassList(k_PredictionOptionUssClassName);
            predictionOption.Add(new Button { text = "On Demand", tooltip = k_OnDemandTooltip, displayTooltipWhenElided = false });
            predictionOption.Add(new Button { text = "Always", tooltip = k_AlwaysTooltip, displayTooltipWhenElided = false });
            predictionOption.Add(new Button { text = "Only on Owner", tooltip = k_OnlyOnOwnerTooltip, displayTooltipWhenElided = false });
            predictionOption.SetValueWithoutNotify(CreatePredictionOptionState(PredictionOption.OnDemand));
            predictionOption.RegisterValueChangedCallback(evt =>
            {
                var option = GetSelectedPredictionOption(evt.newValue);
                WriteProperties(() =>
                {
                    switch (option)
                    {
                        case PredictionOption.Always:
                            supportedGhostModes.intValue = (int)GhostModeMask.Predicted;
                            break;
                        case PredictionOption.OnlyOnOwner:
                            supportedGhostModes.intValue = (int)GhostModeMask.All;
                            defaultGhostMode.enumValueIndex = (int)GhostMode.OwnerPredicted;
                            break;
                        default:
                            supportedGhostModes.intValue = (int)GhostModeMask.All;
                            break;
                    }
                });
                if (option != PredictionOption.OnlyOnOwner)
                    ResetOwnerPredictedDefaults();
            });
            section.Add(predictionOption);
            var onlyOnOwnerButton = predictionOption.GetButton((int)PredictionOption.OnlyOnOwner);

            var ownerPredictedError = CreateActionHelpBox(
                "\"Only on Owner\" requires Has Owner. Enable Has Owner on this ghost, or choose a different Predict option.",
                HelpBoxMessageType.Error,
                k_OwnerPredictedErrorName,
                new Button(() => WriteProperty(hasOwner, p => p.boolValue = true)) { text = "Enable Has Owner" });
            section.Add(ownerPredictedError);

            var startAsChoices = new List<string> { nameof(GhostMode.Interpolated), nameof(GhostMode.Predicted) };
            var startAs = new DropdownField("Start as", startAsChoices, 0) { name = k_StartAsDropdownName, tooltip = k_StartAsTooltip };
            startAs.AddToClassList(DropdownField.alignedFieldUssClassName);
            startAs.AddToClassList(k_NestedIndentUssClassName);
            startAs.RegisterValueChangedCallback(_ =>
                WriteProperty(defaultGhostMode, p => p.enumValueIndex = startAs.index == 1 ? (int)GhostMode.Predicted : (int)GhostMode.Interpolated));
            section.Add(startAs);

            // Base field classes give the subheader the same insets as the field labels below it.
            var rollbackLabel = new Label("Rollback Prediction") { name = k_RollbackPredictionLabelName };
            rollbackLabel.AddToClassList(BaseField<bool>.labelUssClassName);
            var rollbackHeader = new VisualElement();
            rollbackHeader.AddToClassList(BaseField<bool>.ussClassName);
            rollbackHeader.AddToClassList(BaseField<bool>.alignedFieldUssClassName);
            rollbackHeader.AddToClassList(k_IndentUssClassName);
            rollbackHeader.Add(rollbackLabel);
            section.Add(rollbackHeader);
            var rollbackOnSpawn = CreatePropertyField(nameof(BaseGhostSettings.RollbackPredictedSpawnedGhostState), "On Spawn");
            rollbackOnSpawn.AddToClassList(k_NestedIndentUssClassName);
            var rollbackOnStructuralChanges = CreatePropertyField(nameof(BaseGhostSettings.RollbackPredictionOnStructuralChanges), "On Structural Change");
            rollbackOnStructuralChanges.AddToClassList(k_NestedIndentUssClassName);
            section.Add(rollbackOnSpawn);
            section.Add(rollbackOnStructuralChanges);

            var trackInterpolationDelay = CreatePropertyField(nameof(BaseGhostSettings.TrackInterpolationDelay));
            section.Add(trackInterpolationDelay);

            m_Refreshers.Add(() =>
            {
                var supportedModes = (GhostModeMask)supportedGhostModes.intValue;
                var isPredictable = supportedModes != GhostModeMask.Interpolated;
                var supportsAll = supportedModes == GhostModeMask.All;
                var hasSharedOption = TryGetSharedPredictionOption(out var sharedOption);

                enablePrediction.showMixedValue = HasMixedPrediction();
                enablePrediction.SetValueWithoutNotify(isPredictable);
                predictionOption.SetEnabled(isPredictable);
                predictionOption.showMixedValue = !hasSharedOption;
                if (hasSharedOption)
                    predictionOption.SetValueWithoutNotify(CreatePredictionOptionState(sharedOption));
                var canBeOwnerPredicted = hasOwner.boolValue && !hasOwner.hasMultipleDifferentValues;
                SetDisabledReason(onlyOnOwnerButton, canBeOwnerPredicted ? null : k_NeedsHasOwnerReason);
                var isOwnerPredicted = defaultGhostMode.enumValueIndex == (int)GhostMode.OwnerPredicted;
                SetDisplayed(startAs, hasSharedOption && sharedOption == PredictionOption.OnDemand);
                startAs.SetEnabled(isPredictable);
                startAs.showMixedValue = defaultGhostMode.hasMultipleDifferentValues;
                startAs.SetValueWithoutNotify(defaultGhostMode.enumValueIndex == (int)GhostMode.Predicted ? nameof(GhostMode.Predicted) : nameof(GhostMode.Interpolated));

                SetDisplayed(ownerPredictedError, supportsAll && isOwnerPredicted && !hasOwner.boolValue);
                rollbackLabel.SetEnabled(isPredictable);
                rollbackOnSpawn.SetEnabled(isPredictable);
                rollbackOnStructuralChanges.SetEnabled(isPredictable);
                SetDisabledReason(trackInterpolationDelay, hasOwner.boolValue ? null : k_NeedsHasOwnerReason);
            });
            return section;
        }

        VisualElement CreateOptimizationSection()
        {
            var section = CreateSection("Optimization", k_OptimizationSectionName, false);
            var ghostGroup = FindProperty(nameof(BaseGhostSettings.GhostGroup));
            var optimizationMode = FindProperty(nameof(BaseGhostSettings.OptimizationMode));
            var useSingleBaseline = FindProperty(nameof(BaseGhostSettings.UseSingleBaseline));

            var optimizationModeField = CreatePropertyField(nameof(BaseGhostSettings.OptimizationMode));
            section.Add(optimizationModeField);
            var ghostGroupInfo = new HelpBox(GhostObjectEditor.k_GhostGroupForcesDynamicMessage, HelpBoxMessageType.Info) { name = k_GhostGroupInfoName };
            section.Add(ghostGroupInfo);

            // Static mode forces a single baseline, so the toggle shows true without overwriting the user's value.
            var useSingleBaselineToggle = new Toggle("Use Single Baseline") { name = k_UseSingleBaselineToggleName, tooltip = useSingleBaseline.tooltip };
            useSingleBaselineToggle.AddToClassList(Toggle.alignedFieldUssClassName);
            useSingleBaselineToggle.RegisterValueChangedCallback(evt => WriteProperty(useSingleBaseline, p => p.boolValue = evt.newValue));
            section.Add(useSingleBaselineToggle);
            var staticInfo = new HelpBox(GhostObjectEditor.k_StaticForcesSingleBaselineMessage, HelpBoxMessageType.Info) { name = k_StaticOptimizationInfoName };
            section.Add(staticInfo);

            section.Add(CreatePropertyField(nameof(BaseGhostSettings.UsePreSerialization)));
            section.Add(CreateUniformScaleField());

            m_Refreshers.Add(() =>
            {
                var isStatic = optimizationMode.enumValueIndex == (int)GhostOptimizationMode.Static && !optimizationMode.hasMultipleDifferentValues;
                optimizationModeField.SetEnabled(!ghostGroup.boolValue);
                SetDisplayed(ghostGroupInfo, ghostGroup.boolValue);
                SetDisplayed(staticInfo, isStatic);
                useSingleBaselineToggle.SetEnabled(!isStatic);
                useSingleBaselineToggle.showMixedValue = !isStatic && useSingleBaseline.hasMultipleDifferentValues;
                useSingleBaselineToggle.SetValueWithoutNotify(isStatic || useSingleBaseline.boolValue);
            });
            return section;
        }

        VisualElement CreateUniformScaleField()
        {
            var property = FindProperty(nameof(GhostObject.UseUniformScale));
            var field = new PropertyField(property, "Uniform Scale");
            var lastValue = property.boolValue;
            field.RegisterValueChangeCallback(evt =>
            {
                // The change event also fires on (re)bind: only react to actual value changes.
                var newValue = evt.changedProperty.boolValue;
                if (newValue == lastValue)
                    return;
                lastValue = newValue;

                // Changes the entity archetype (PostTransformMatrix presence), so the inspection preview must rebake.
                GhostAuthoringInspectionComponent.forceBake = true;
                foreach (var t in m_Editor.targets)
                {
                    var ghostObject = (GhostObject)t;
                    if (ghostObject.UseUniformScale)
                        GhostObjectEditor.RemovePostTransformMatrixOverrides(ghostObject.gameObject);
                }
            });
            return field;
        }

        VisualElement CreateAdvancedSection()
        {
            var section = CreateSection("Advanced", k_AdvancedSectionName, false);
            var hasOwner = FindProperty(nameof(BaseGhostSettings.HasOwner));

            section.Add(CreatePropertyField(GetBackingFieldName(nameof(GhostObject.DelaySpawning)), "Delayed Spawn"));
            section.Add(CreatePropertyField(nameof(BaseGhostSettings.GhostGroup)));
            var supportAutoCommandTarget = CreatePropertyField(nameof(BaseGhostSettings.SupportAutoCommandTarget));
            section.Add(supportAutoCommandTarget);
            section.Add(CreatePropertyField(nameof(GhostObject.SkipAutomaticPrefabRegistration)));
            section.Add(CreateSnapshotHistoryField());

            var fullTickSmoothing = CreatePropertyField(nameof(BaseGhostSettings.FullTickSmoothing));
            section.Add(fullTickSmoothing);

            section.Add(CreateCustomizeSerializationToggle());

            m_Refreshers.Add(() =>
            {
                SetDisabledReason(supportAutoCommandTarget, hasOwner.boolValue ? null : k_NeedsHasOwnerReason);
                SetDisabledReason(fullTickSmoothing, GhostObjectEditor.GetFullTickSmoothingDisabledReason(m_Ghost, globalConfig));
            });
            return section;
        }

        VisualElement CreateSnapshotHistoryField()
        {
            var row = new VisualElement();
            row.AddToClassList(k_FieldRowUssClassName);
            var field = CreatePropertyField(nameof(BaseGhostSettings.SnapshotHistorySize));
            row.Add(field);
            var slots = new Label();
            slots.AddToClassList(k_SuffixLabelUssClassName);
            row.Add(slots);
            m_Refreshers.Add(() =>
            {
                var tickRate = GhostObjectEditor.ResolveTickRate(globalConfig);
                slots.text = GhostObjectEditor.GetSnapshotHistoryText(m_Ghost, tickRate);
                slots.tooltip = GhostObjectEditor.GetSnapshotHistoryTooltip(m_Ghost, tickRate);
            });
            return row;
        }

        bool AnyTargetHasRigidbody()
        {
            foreach (var t in m_Editor.targets)
            {
                if (((GhostObject)t).GetComponent<Rigidbody>() != null)
                    return true;
            }
            return false;
        }

        VisualElement CreateRigidbodyReplicationToggle()
        {
            var toggle = new Toggle(GhostObjectEditor.k_ReplicateRigidbodyToggleName)
            {
                name = k_RigidbodyReplicationToggleName,
                tooltip = GhostObjectEditor.k_ReplicateRigidbodyToggleTooltip,
            };
            toggle.AddToClassList(Toggle.alignedFieldUssClassName);
            toggle.RegisterValueChangedCallback(evt => m_Editor.SetRigidbodyReplication(evt.newValue));

            bool? firstValue = null;
            var mixedValues = false;
            foreach (var t in m_Editor.targets)
            {
                var ghost = (GhostObject)t;
                if (ghost.GetComponent<Rigidbody>() == null)
                    continue;
                var hasGhostRigidbody = ghost.GetComponent<GhostRigidbody>() != null;
                firstValue ??= hasGhostRigidbody;
                mixedValues |= hasGhostRigidbody != firstValue;
            }
            toggle.SetValueWithoutNotify(firstValue == true);
            toggle.showMixedValue = mixedValues;
            return toggle;
        }

        VisualElement CreateCustomizeSerializationToggle()
        {
            var toggle = new Toggle("Customize Serialization") { name = k_CustomizeSerializationToggleName };
            toggle.AddToClassList(Toggle.alignedFieldUssClassName);
            toggle.RegisterValueChangedCallback(evt =>
            {
                GhostObjectEditor.TryAddRemoveTargetMonoBehaviour<GhostAuthoringInspectionComponent>(evt.newValue, m_Ghost.gameObject, m_Ghost.GetComponentIndex());
            });

            var firstValue = m_Ghost.GetComponent<GhostAuthoringInspectionComponent>() != null;
            var mixedValues = false;
            foreach (var t in m_Editor.targets)
            {
                if ((((GhostObject)t).GetComponent<GhostAuthoringInspectionComponent>() != null) != firstValue)
                {
                    mixedValues = true;
                    break;
                }
            }
            toggle.SetValueWithoutNotify(firstValue);
            toggle.showMixedValue = mixedValues;
            return toggle;
        }

        /// <summary>A send rate slider from 1 Hz to the network tick rate, where the right end means every snapshot (0).</summary>
        VisualElement CreateFrequencySliderWithInput(string label, string name, SerializedProperty property)
        {
            var slider = new SliderInt(label, 1, 1) { name = name, tooltip = property.tooltip };
            slider.AddToClassList(SliderInt.alignedFieldUssClassName);
            var input = new IntegerField { tooltip = property.tooltip };
            input.AddToClassList(SliderInt.textFieldClassName);
            slider.Add(input);

            void Write(int sliderValue)
            {
                var newValue = GhostObjectInspectorPresets.SliderValueToSendRate(sliderValue, (int)slider.highValue);
                if (property.hasMultipleDifferentValues || newValue != property.intValue)
                    WriteProperty(property, p => p.intValue = newValue);
            }
            slider.RegisterValueChangedCallback(evt => Write(evt.newValue));
            input.RegisterValueChangedCallback(evt => Write(evt.newValue));

            m_Refreshers.Add(() =>
            {
                var tickRate = Math.Min(GhostObjectEditor.ResolveTickRate(globalConfig).NetworkTickRate, byte.MaxValue);
                var sliderValue = GhostObjectInspectorPresets.SendRateToSliderValue(property.intValue, tickRate);
                slider.highValue = tickRate;
                slider.showMixedValue = property.hasMultipleDifferentValues;
                input.showMixedValue = property.hasMultipleDifferentValues;
                slider.SetValueWithoutNotify(sliderValue);
                input.SetValueWithoutNotify(sliderValue);
            });
            return slider;
        }

        /// <summary>A Score slider on two logarithmic segments, so typical importances get most of the track.</summary>
        VisualElement CreateScoreSliderWithInput(string label, string name, SerializedProperty property)
        {
            var slider = new Slider(label, 0f, 1f) { name = name, tooltip = property.tooltip };
            slider.AddToClassList(Slider.alignedFieldUssClassName);
            slider.RegisterValueChangedCallback(evt =>
            {
                var newValue = GhostObjectInspectorPresets.ScorePositionToValue(evt.newValue);
                if (property.hasMultipleDifferentValues || newValue != property.intValue)
                    WriteProperty(property, p => p.intValue = newValue);
            });

            var input = new IntegerField { tooltip = property.tooltip };
            input.AddToClassList(Slider.textFieldClassName);
            input.BindProperty(property);
            input.RegisterValueChangedCallback(evt =>
            {
                var clamped = Math.Clamp(evt.newValue, 1, GhostObjectInspectorPresets.k_MaxImportance);
                if (clamped != evt.newValue)
                    input.value = clamped;
            });
            slider.Add(input);

            m_Refreshers.Add(() =>
            {
                var position = GhostObjectInspectorPresets.ScoreValueToPosition(property.intValue);
                slider.highValue = Math.Max(1f, position);
                slider.showMixedValue = property.hasMultipleDifferentValues;
                slider.SetValueWithoutNotify(position);
            });
            return slider;
        }

    }
}
