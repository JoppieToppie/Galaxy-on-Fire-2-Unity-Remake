using System;
using System.Collections.Generic;
using UnityEngine;
using GoF2Remake.Data;

namespace GoF2Remake
{
    /// <summary>Thermal policy: quality first, then the cap (never above a player's own cap), then one preset lower. Each step
    /// remembers the options it changed and their values before; cooling undoes the latest step, except an option the player
    /// changed since (CodeRabbit, PR 31: a step count alone couldn't say what to restore).</summary>
    public static class DuoHeatResponse
    {
        public const int StepNone = 0, StepQuality = 1, StepCap = 2, StepPreset = 3, StepScale = 4;
        /// <summary>The render scale the spatial upscalers' steps stop at, and one step.</summary>
        public const float MinScale = 0.5f, ScaleStep = 0.1f;
        public static event Action<string> SteppedDown;
        static GameObject host;
        static float next, coolSince;
        static bool noted;

        /// <summary>One option a step changed: its value before the step and the value the step set.</summary>
        struct Change { public string key; public float before, after; }
        static readonly List<Change[]> steps = new List<Change[]>();
        /// <summary>The options a step can change: the presets' and the upscaler quality and frame rate.</summary>
        static readonly string[] TrackedKeys = BuildTrackedKeys();

        public static void Install()
        {
            if (host != null) return;
            host = new GameObject("Duo heat response");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<Runner>();
        }

        /// <summary>The next reduction. 'qualityModes': the active upscaler has quality modes (DLSS, FSR 2+, XeSS, STP); the
        /// spatial ones (FSR 1, MetalFX Spatial), MetalFX Temporal (its input is the render scale; the framework's quality
        /// isn't applied to it) and none step the render scale instead, down to MinScale. Custom (a mix of options) isn't a
        /// preset above Ultra: no preset step from it.</summary>
        public static int StepDown(int thermal, int playerCap, bool qualityModes, ref int quality, ref float scale, ref int cap, ref int preset)
        {
            if (thermal < (int)DuoThermalState.Serious) return StepNone;
            if (qualityModes && quality < 4) { quality++; return StepQuality; }
            if (!qualityModes && scale > MinScale + 0.001f) { scale = Mathf.Max(MinScale, scale - ScaleStep); return StepScale; }
            if (playerCap == 0 || playerCap > 60) { cap = 60; return StepCap; }
            if (preset > Settings.PresetLow && preset <= Settings.PresetUltra) { preset--; return StepPreset; }
            return StepNone;
        }
        /// <summary>StepDown for an upscaler with quality modes.</summary>
        public static int StepDown(int thermal, int playerCap, ref int quality, ref int cap, ref int preset)
        {
            float scale = 0f;
            return StepDown(thermal, playerCap, true, ref quality, ref scale, ref cap, ref preset);
        }

        /// <summary>Whether the active upscaler takes the upscaler quality (else the render scale is stepped).</summary>
        public static bool HasQualityModes(int upscaler) => upscaler == Settings.UpscalerDlss || upscaler == Settings.UpscalerFsrTemporal
            || upscaler == Settings.UpscalerXess || upscaler == Settings.UpscalerStp;

        /// <summary>Applies the next reduction to the options and remembers it; false when nothing is left to reduce.</summary>
        public static bool ApplyStep(int thermal, bool qualityModes)
        {
            int quality = Settings.UpscalerQuality, cap = Settings.FrameRateLimit(Settings.FrameRate), preset = CurrentPreset();
            float scale = Settings.RenderScale > 0f ? Settings.RenderScale : 1f;
            var before = Snapshot();
            switch (StepDown(thermal, cap, qualityModes, ref quality, ref scale, ref cap, ref preset))
            {
                case StepQuality: Settings.UpscalerQuality = quality; break;
                case StepScale: Settings.RenderScale = scale; break;
                case StepCap: Settings.FrameRate = FrameRate.Fps60; break;
                case StepPreset: Settings.ApplyPreset(preset); break;
                default: return false;
            }
            var changes = new List<Change>();
            for (int i = 0; i < TrackedKeys.Length; i++)
            {
                float after = Value(TrackedKeys[i]);
                if (!Mathf.Approximately(after, before[i])) changes.Add(new Change { key = TrackedKeys[i], before = before[i], after = after });
            }
            if (changes.Count == 0) return false;
            steps.Add(changes.ToArray());
            if (!noted) { noted = true; SteppedDown?.Invoke(Localization.Extra("heatAdapted", "Performance reduced to keep the phone cool.")); }
            return true;
        }

        /// <summary>Undoes the latest step: each option it changed goes back, unless the player changed that option since.</summary>
        public static bool RestoreLatest()
        {
            if (steps.Count == 0) return false;
            var changes = steps[steps.Count - 1];
            steps.RemoveAt(steps.Count - 1);
            foreach (var c in changes)
                if (Mathf.Approximately(Value(c.key), c.after)) SetValue(c.key, c.before);
            return true;
        }

        /// <summary>The steps taken and not yet undone.</summary>
        public static int StepsTaken => steps.Count;
        /// <summary>Forgets the steps (tests).</summary>
        public static void ResetSteps() { steps.Clear(); noted = false; coolSince = 0; }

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
                    if (ApplyStep(thermal, HasQualityModes(Bootstrap.ActiveUpscaler))) Bootstrap.ApplyAllForDuoHeat();
                }
                else if (thermal <= (int)DuoThermalState.Fair && steps.Count > 0)
                {
                    if (coolSince == 0) coolSince = Time.unscaledTime;
                    if (Time.unscaledTime - coolSince < 20f) return;
                    coolSince = Time.unscaledTime;   // the next step back after another 20 s of cool
                    if (RestoreLatest()) Bootstrap.ApplyAllForDuoHeat();
                }
            }
        }

        /// <summary>The preset every option matches, else Custom.</summary>
        static int CurrentPreset()
        {
            for (int p = Settings.PresetLow; p <= Settings.PresetUltra; p++)
            {
                bool same = true;
                foreach (var key in Settings.PresetKeys)
                    if (!Mathf.Approximately(Value(key), Settings.PresetValue(p, key))) { same = false; break; }
                if (same) return p;
            }
            return Settings.PresetCustom;
        }

        static string[] BuildTrackedKeys()
        {
            var keys = new List<string>(Settings.PresetKeys) { "upscalerQuality", "frameRate" };
            return keys.ToArray();
        }

        static float[] Snapshot()
        {
            var values = new float[TrackedKeys.Length];
            for (int i = 0; i < values.Length; i++) values[i] = Value(TrackedKeys[i]);
            return values;
        }

        static float Value(string key) => key switch
        {
            "renderScale" => Settings.RenderScale, "upscaler" => Settings.Upscaler, "msaa" => Settings.Msaa,
            "postAa" => Settings.PostAntialiasing, "bloomStyle" => Settings.BloomStyle, "hangarShadows" => Settings.HangarShadows,
            "hangarDof" => Settings.HangarDepthOfField ? 1f : 0f, "lensFlare" => Settings.LensFlare ? 1f : 0f,
            "npcPlayerEngines" => Settings.NpcPlayerEngines ? 1f : 0f, "lods" => Settings.Lods ? 1f : 0f,
            "textureQuality" => Settings.TextureQuality, "fireSmoke" => Settings.FireSmoke ? 1f : 0f, "fog" => Settings.Fog ? 1f : 0f,
            "detailDistance" => Settings.DetailDistance, "textureFiltering" => Settings.TextureFiltering,
            "liveSkies" => Settings.LiveSkies ? 1f : 0f, "upscalerQuality" => Settings.UpscalerQuality, "frameRate" => (float)Settings.FrameRate,
            _ => float.NaN,
        };

        static void SetValue(string key, float v)
        {
            int i = Mathf.RoundToInt(v);
            bool b = v > 0.5f;
            switch (key)
            {
                case "renderScale": Settings.RenderScale = v; break;
                case "upscaler": Settings.Upscaler = i; break;
                case "msaa": Settings.Msaa = i; break;
                case "postAa": Settings.PostAntialiasing = i; break;
                case "bloomStyle": Settings.BloomStyle = i; break;
                case "hangarShadows": Settings.HangarShadows = i; break;
                case "hangarDof": Settings.HangarDepthOfField = b; break;
                case "lensFlare": Settings.LensFlare = b; break;
                case "npcPlayerEngines": Settings.NpcPlayerEngines = b; break;
                case "lods": Settings.Lods = b; break;
                case "textureQuality": Settings.TextureQuality = i; break;
                case "fireSmoke": Settings.FireSmoke = b; break;
                case "fog": Settings.Fog = b; break;
                case "detailDistance": Settings.DetailDistance = i; break;
                case "textureFiltering": Settings.TextureFiltering = i; break;
                case "liveSkies": Settings.LiveSkies = b; break;
                case "upscalerQuality": Settings.UpscalerQuality = i; break;
                case "frameRate": Settings.FrameRate = (FrameRate)i; break;
            }
        }
    }
}
