using System.Collections.Generic;
using UnityEngine;

#if GOF2_STEAM_FRAME_VR
using Valve.OpenXR.Utils;
using UnityEngine.XR.OpenXR;
#endif

namespace GoF2Remake.Vr
{
    /// <summary>Native Steam Frame policy. Values are centralized for device tuning.</summary>
    public static class SteamFrameRuntime
    {
        public readonly struct ControllerBinding
        {
            public readonly string gameControl, frameControl;
            public ControllerBinding(string gameControl, string frameControl) { this.gameControl = gameControl; this.frameControl = frameControl; }
        }

        public static readonly ControllerBinding[] ControllerBindings =
        {
            new ControllerBinding("left/right sticks", "thumbstick"),
            new ControllerBinding("triggers", "trigger"),
            new ControllerBinding("grips", "grip"),
            new ControllerBinding("A/B", "right faceButtonBottom/faceButtonOutside"),
            new ControllerBinding("X/Y", "left faceButtonBottom/faceButtonOutside"),
            new ControllerBinding("menu", "left menu (view)"),
            new ControllerBinding("view/actions", "left/right thumbstickClicked"),
        };
        public const int MinimumAndroidApi = 29;
        // The defaults of the Graphics options in this build (Settings.Default); the player can change them.
        public const int MobileMsaa = Data.Settings.FrameMsaa;
        public const float RenderScale = Data.Settings.FrameRenderScale;
        public const float LodBias = 0.85f;
        public const float ShadowDistance = 28f;
        public const int TextureMipmapLimit = 1;
        public const int ParticleBudget = 128;

        public static bool IsBuild
        {
#if GOF2_STEAM_FRAME_VR
            get => true;
#else
            get => false;
#endif
        }

        public static bool IsLocalFrame
        {
#if GOF2_STEAM_FRAME_VR
            get => ValveOpenXRSystemInfoFeature.IsInitialized() && ValveOpenXRSystemInfoFeature.IsLocalSteamFrame();
#else
            get => false;
#endif
        }

        public static string SystemName
        {
#if GOF2_STEAM_FRAME_VR
            get => ValveOpenXRSystemInfoFeature.GetSystemName();
#else
            get => null;
#endif
        }

        public static string ControllerLabel => IsLocalFrame ? "Frame" : "Controller";

        public static List<float> SupportedRefreshRates()
        {
            var result = new List<float>();
#if GOF2_STEAM_FRAME_VR
            var feature = OpenXRSettings.Instance != null ? OpenXRSettings.Instance.GetFeature<ValveOpenXRRefreshRateFeature>() : null;
            if (feature != null && feature.initialized) feature.EnumerateRefreshRates(ref result);
#endif
            result.Sort();
            return result;
        }

        public static void ApplyRefreshRate()
        {
#if GOF2_STEAM_FRAME_VR
            var rates = SupportedRefreshRates();
            var feature = OpenXRSettings.Instance != null ? OpenXRSettings.Instance.GetFeature<ValveOpenXRRefreshRateFeature>() : null;
            if (feature == null || rates.Count == 0) return;
            int index = SettingsRefreshRateIndex < 0 ? rates.Count - 1 : Mathf.Clamp(SettingsRefreshRateIndex, 0, rates.Count - 1);
            feature.SetRefreshRate(rates[index]);
#endif
        }

        public static int SettingsRefreshRateIndex
        {
            get => PlayerPrefs.GetInt("steamFrameRefreshRate", -1);
            set => PlayerPrefs.SetInt("steamFrameRefreshRate", value);
        }

        public static void ApplyPacing()
        {
            if (!IsBuild) return;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
        }

        public static int SelectHighestHeldRate(IReadOnlyList<float> rates, float measuredFrameMs)
        {
            if (rates == null || rates.Count == 0) return -1;
            float max = 1000f / Mathf.Max(0.1f, measuredFrameMs);
            int chosen = 0;
            for (int i = 0; i < rates.Count; i++) if (rates[i] <= max + 0.01f) chosen = i;
            return chosen;
        }

#if GOF2_STEAM_FRAME_VR
        public static IReadOnlyList<float> RefreshRates(ValveOpenXRRefreshRateFeature feature)
        {
            var result = new List<float>();
            if (feature != null && feature.initialized) feature.EnumerateRefreshRates(ref result);
            result.Sort();
            return result;
        }
#endif
    }
}
