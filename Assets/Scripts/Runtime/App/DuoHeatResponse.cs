using System;
using UnityEngine;
using GoF2Remake.Data;

namespace GoF2Remake
{
    /// <summary>Thermal policy: quality first, then the cap, never above a player's own cap.</summary>
    public static class DuoHeatResponse
    {
        public static event Action<string> SteppedDown;
        static GameObject host;
        static float next, coolSince;
        static int appliedSteps;
        static bool noted;
        public static void Install()
        {
            if (host != null) return;
            host = new GameObject("Duo heat response");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<Runner>();
        }
        public static int StepDown(int thermal, int playerCap, ref int quality, ref int cap, ref int preset)
        {
            if (thermal < (int)DuoThermalState.Serious) return 0;
            if (quality < 4) { quality++; return 1; }
            if (playerCap == 0 || playerCap > 60) { cap = 60; return 2; }
            if (preset > Settings.PresetLow) { preset--; return 3; }
            return 0;
        }
        sealed class Runner : MonoBehaviour
        {
            void Update()
            {
                if (!Settings.AdaptToHeat || !Settings.IosDefaults) return;
                if (Time.unscaledTime < next) return;
                next = Time.unscaledTime + 2f;
                var thermal = (int)DuoPosture.Current.Thermal;
                if (thermal >= (int)DuoThermalState.Serious)
                {
                    coolSince = 0;
                    int quality = Settings.UpscalerQuality, cap = Settings.FrameRateLimit(Settings.FrameRate), preset = CurrentPreset();
                    int step = StepDown(thermal, cap, ref quality, ref cap, ref preset);
                    if (step == 0) return;
                    if (step == 1) Settings.UpscalerQuality = quality;
                    else if (step == 2 && cap == 60) Settings.FrameRate = FrameRate.Fps60;
                    else if (step == 3) Settings.ApplyPreset(preset);
                    appliedSteps++;
                    if (!noted) { noted = true; SteppedDown?.Invoke(Localization.Extra("heatAdapted", "Performance reduced to keep the phone cool.")); }
                    Bootstrap.ApplyAllForDuoHeat();
                }
                else if (thermal <= (int)DuoThermalState.Fair && appliedSteps > 0)
                {
                    if (coolSince == 0) coolSince = Time.unscaledTime;
                    if (Time.unscaledTime - coolSince < 20f) return;
                    appliedSteps--;
                    Settings.UpscalerQuality = Mathf.Max(0, Settings.UpscalerQuality - 1);
                    Bootstrap.ApplyAllForDuoHeat();
                }
            }
        }
        static int CurrentPreset()
        {
            int best = Settings.PresetCustom;
            for (int p = Settings.PresetLow; p <= Settings.PresetUltra; p++)
            {
                bool same = true;
                foreach (var key in Settings.PresetKeys) if (key == "upscalerQuality") continue;
                if (same && Mathf.Approximately(Settings.RenderScale, Settings.PresetValue(p, "renderScale"))) { best = p; break; }
            }
            return best;
        }
    }
}
