// VrSetup.cs
// "GoF2 > Setup > Configure VR (OpenXR)": the project's XR setup for PC VR (VrMode), idempotent. XR Plug-in Management for
// Standalone with the OpenXR loader, but not started with the player (Initialize XR on Startup off: VR only with the -vr
// launch flag, VrMode starts the loader itself), and OpenXR's controller profiles (Oculus / Meta Touch, Valve Index, HTC
// Vive, Windows Mixed Reality, HP Reverb G2, the Khronos simple controller) so the usual headsets' controllers map onto the
// Input System's XRController layouts.

using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;
using UnityEditor.XR.OpenXR.Features;

namespace GoF2Remake.EditorTools
{
    public static class VrSetup
    {
        const string PerTargetPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";

        [MenuItem("GoF2/Setup/Configure VR (OpenXR)", priority = 401)]
        public static void Configure()
        {
            Configure(BuildTargetGroup.Standalone);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("GoF2 > Setup > Configure Steam Frame native VR", priority = 402)]
        public static void ConfigureSteamFrame()
        {
            Configure(BuildTargetGroup.Android);
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (settings != null)
            {
                settings.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
                var unityFoveation = settings.GetFeature<FoveatedRenderingFeature>();
                if (unityFoveation != null) unityFoveation.enabled = true;
                foreach (var feature in settings.GetFeatures<OpenXRFeature>())
                {
                    if (feature is MetaQuestFeature || feature is OculusQuestFeature)
                        feature.enabled = false;
                    EditorUtility.SetDirty(feature);
                }
            }
            OpenXRFeatureSetManager.InitializeFeatureSets();
            var valve = OpenXRFeatureSetManager.GetFeatureSetWithId(BuildTargetGroup.Android, "com.valvesoftware.openxr.utils.featureset");
            if (valve == null) throw new System.InvalidOperationException("Valve OpenXR Utils feature set is not installed.");
            valve.isEnabled = true;
            OpenXRFeatureSetManager.SetFeaturesFromEnabledFeatureSets(BuildTargetGroup.Android);
            AssetDatabase.SaveAssets();
            Debug.Log("VrSetup: Steam Frame Android configuration enabled; phone builds remain loader-free unless the Frame profile is active.");
        }

        static void Configure(BuildTargetGroup group)
        {
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.settingsKey, out XRGeneralSettingsPerBuildTarget perTarget) || perTarget == null)
            {
                perTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(PerTargetPath);
                if (perTarget == null)
                {
                    perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(perTarget, PerTargetPath);
                }
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, perTarget, true);
            }
            if (!perTarget.HasSettingsForBuildTarget(group)) perTarget.CreateDefaultSettingsForBuildTarget(group);
            if (!perTarget.HasManagerSettingsForBuildTarget(group)) perTarget.CreateDefaultManagerSettingsForBuildTarget(group);
            var general = perTarget.SettingsForBuildTarget(group);
            general.InitManagerOnStart = false;   // VR only with -vr (VrMode starts the loader)
            bool assigned = XRPackageMetadataStore.AssignLoader(general.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", group);

            var openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            int profiles = 0;
            bool gaze = false, foveation = false;
            if (openXr != null)
            {
                foreach (var feature in openXr.GetFeatures<OpenXRFeature>())
                {
                    bool want = feature is OculusTouchControllerProfile || feature is MetaQuestTouchPlusControllerProfile
                                || feature is ValveIndexControllerProfile || feature is HTCViveControllerProfile
                                || feature is MicrosoftMotionControllerProfile || feature is HPReverbG2ControllerProfile
                                || feature is KHRSimpleControllerProfile;
                    if (feature is EyeGazeInteraction)
                    {
                        feature.enabled = true; // XR_EXT_eye_gaze_interaction is optional; the feature declines cleanly when absent.
                        gaze = true;
                    }
                    if (feature is FoveatedRenderingFeature)
                    {
                        feature.enabled = true; // the runtime may omit the listed foveation extensions without blocking OpenXR.
                        foveation = true;
                    }
                    if (!want) continue;
                    feature.enabled = true;
                    profiles++;
                    EditorUtility.SetDirty(feature);
                }
                EditorUtility.SetDirty(openXr);
            }
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(perTarget);
            Debug.Log($"VrSetup: OpenXR loader for {group} {(assigned ? "assigned" : "already assigned")}, start on launch off, {profiles} controller profiles, eye gaze {(gaze ? "on" : "missing")}, foveation {(foveation ? "on" : "missing")}.");
        }
    }
}
