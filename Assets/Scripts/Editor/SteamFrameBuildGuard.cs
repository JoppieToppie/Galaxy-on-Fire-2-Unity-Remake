using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace GoF2Remake.EditorTools
{
    /// <summary>Temporarily selects the Android XR configuration for the Frame profile only.</summary>
    public sealed class SteamFrameBuildGuard : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public int callbackOrder => -1000;
        const string Define = "GOF2_STEAM_FRAME_VR";

        static bool IsFrameProfile()
        {
            var defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android);
            return defines.Contains(Define);
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;
            var frame = IsFrameProfile();
            if (!frame)
            {
                DisableAndroidXr();
                return;
            }
            EnableAndroidXr();
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan });
            Debug.Log("SteamFrameBuildGuard: Frame profile; Android OpenXR, Valve Utils, ARM64, IL2CPP, Vulkan, API 29+ and no phone pacing cap.");
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.Android) DisableAndroidXr();
        }

        static void EnableAndroidXr()
        {
            OpenXRFeatureSetManager.InitializeFeatureSets();
            var valveSet = OpenXRFeatureSetManager.GetFeatureSetWithId(BuildTargetGroup.Android, "com.valvesoftware.openxr.utils.featureset");
            if (valveSet == null) throw new BuildFailedException("Valve OpenXR Utils feature set is not installed.");
            valveSet.isEnabled = true;
            OpenXRFeatureSetManager.SetFeaturesFromEnabledFeatureSets(BuildTargetGroup.Android);
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.settingsKey, out XRGeneralSettingsPerBuildTarget perTarget)) return;
            var general = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            if (general == null) return;
            general.InitManagerOnStart = true;
            XRPackageMetadataStore.AssignLoader(general.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", BuildTargetGroup.Android);
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (settings == null) return;
            settings.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            foreach (var feature in settings.GetFeatures<OpenXRFeature>())
            {
                if (feature is UnityEngine.XR.OpenXR.Features.MetaQuestSupport.MetaQuestFeature
                    || feature is UnityEngine.XR.OpenXR.Features.MetaQuestSupport.OculusQuestFeature)
                    feature.enabled = false;
                if (feature.GetType().FullName == "Valve.OpenXR.Utils.ValveOpenXRRenderRegionsFeature")
                {
                    var serialized = new SerializedObject(feature);
                    var symmetric = serialized.FindProperty("symmetricProjection");
                    if (symmetric != null) symmetric.boolValue = true;
                    var mode = serialized.FindProperty("multiviewRenderRegionsOptimizationMode");
                    if (mode != null) mode.enumValueIndex = 1;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                EditorUtility.SetDirty(feature);
            }
            EditorUtility.SetDirty(general);
        }

        static void DisableAndroidXr()
        {
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.settingsKey, out XRGeneralSettingsPerBuildTarget perTarget)) return;
            var general = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            if (general == null) return;
            general.InitManagerOnStart = false;
            for (int i = general.Manager.loaders.Count - 1; i >= 0; i--) general.Manager.TryRemoveLoader(general.Manager.loaders[i]);
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (settings != null)
                foreach (var feature in settings.GetFeatures<OpenXRFeature>())
                {
                    feature.enabled = false;
                    EditorUtility.SetDirty(feature);
                }
            EditorUtility.SetDirty(general);
            AssetDatabase.SaveAssets();
        }
    }
}
