// SettingsStaged.cs
// Settings: the staged options (the Graphics tab's Apply) (part of the partial Settings; its fields are in Settings.cs).

using System;
using System.Collections.Generic;
using UnityEngine;
using R = GoF2Remake.Data.SessionRules;

namespace GoF2Remake.Data
{
    public static partial class Settings
    {
        /// <summary>Changes wait for Apply.</summary>
        public static bool HasStaged => staged.Count > 0 || stagedFrameRefreshRate.HasValue;
        static int? stagedFrameRefreshRate;
        static bool StagedNow => stagedView > 0 && appliedView == 0;
        public static void BeginStaging() => Staging = true;
        /// <summary>The options screen closed: what was not applied is dropped.</summary>
        public static void EndStaging()
        {
            Staging = false;
            stagedView = 0;
            DiscardStaged();
        }
        /// <summary>These options are no longer waiting for Apply (something else set them for good meanwhile).</summary>
        public static void Unstage(params string[] keys)
        {
            bool had = false;
            foreach (var key in keys) had |= staged.Remove(key);
            if (had) StagedChanged?.Invoke();
        }
        public static void DiscardStaged()
        {
            if (staged.Count == 0 && !stagedFrameRefreshRate.HasValue) return;
            staged.Clear();
            stagedFrameRefreshRate = null;
            StagedChanged?.Invoke();
        }
        /// <summary>Writes the staged changes, with one Changed.</summary>
        public static void ApplyStaged()
        {
            if (staged.Count == 0 && !stagedFrameRefreshRate.HasValue) return;
            var values = new List<KeyValuePair<string, float>>(staged);
            staged.Clear();
            foreach (var kv in values)
            {
                WriteQuiet(kv.Key, kv.Value);
                if (kv.Key != "cosmeticExperienceCustom" && ExperiencePresets.Contains(true, kv.Key)) WriteQuiet("cosmeticExperienceCustom", 1f);
                if (kv.Key != "gameplayExperienceCustom" && ExperiencePresets.Contains(false, kv.Key)) WriteQuiet("gameplayExperienceCustom", 1f);
            }
            if (stagedFrameRefreshRate.HasValue) { PlayerPrefs.SetInt("steamFrameRefreshRate", stagedFrameRefreshRate.Value); stagedFrameRefreshRate = null; }
            PlayerPrefs.Save();
            StagedChanged?.Invoke();
            RaiseChanged();
        }
        public static int FrameRefreshRateIndex
        {
            get => stagedView > 0 && appliedView == 0 && stagedFrameRefreshRate.HasValue ? stagedFrameRefreshRate.Value : PlayerPrefs.GetInt("steamFrameRefreshRate", -1);
            set
            {
                if (StagedNow) { if (value == PlayerPrefs.GetInt("steamFrameRefreshRate", -1)) stagedFrameRefreshRate = null; else stagedFrameRefreshRate = value; StagedChanged?.Invoke(); }
                else PlayerPrefs.SetInt("steamFrameRefreshRate", value);
            }
        }
        /// <summary>Until disposed, options are read and written as staged (nothing without an open options screen).</summary>
        public static StagedScope ViewStaged() => new StagedScope(Staging, false);
        /// <summary>Until disposed, options are read as applied, inside ViewStaged too.</summary>
        public static StagedScope ViewApplied() => new StagedScope(true, true);
        static void Stage(string key, float value)
        {
            // Back at the applied value: nothing to apply for it (the cache holds what the rows read before the change).
            float applied = cache.TryGetValue(key, out var c) ? c : PlayerPrefs.GetFloat(Prefix + key, float.NaN);
            if (Mathf.Approximately(applied, value)) { if (!staged.Remove(key)) return; }
            else if (staged.TryGetValue(key, out var was) && Mathf.Approximately(was, value)) return;
            else staged[key] = value;
            StagedChanged?.Invoke();
        }
        static void RaiseChanged()
        {
            appliedView++;
            try { Changed?.Invoke(); }
            finally { appliedView--; }
        }
        static float Get(string key, float fallback)
        {
            if (defaultReads >= 0) { defaultReads++; return fallback; }
            if (stagedView > 0 && appliedView == 0 && staged.TryGetValue(key, out var pending)) return pending;
            if (cache.TryGetValue(key, out var v)) return v;
            v = PlayerPrefs.GetFloat(Prefix + key, fallback);
            cache[key] = v;
            return v;
        }
        static bool GetBool(string key, bool fallback) => Get(key, fallback ? 1f : 0f) > 0.5f;
        static void SetBool(string key, bool value) => Set(key, value ? 1f : 0f);
        static void SetQuiet(string key, float value)
        {
            if (StagedNow) { Stage(key, value); return; }
            WriteQuiet(key, value);
        }
        static void WriteQuiet(string key, float value)
        {
            PlayerPrefs.SetFloat(Prefix + key, value);
            cache[key] = value;
        }
        /// <summary>Remake (2026-11-27, #371: "Skies" EVERSPACE 2 style crashed a Realme phone, and every start after hung at
        /// the loading screen, the option out of reach): each start is marked until the main menu has been up a few seconds
        /// (StartupReached); a start that finds the mark of one that never got there puts the skies the menu's background
        /// builds back to the original's. True when it did.</summary>
        public static bool GuardStartup()
        {
            bool failed = PlayerPrefs.GetInt(Prefix + StartupKey, 0) == 1 && (SkyStyle != SkyOriginal || NebulaClouds);
            if (failed)
            {
                WriteQuiet("skyStyle", SkyOriginal);
                WriteQuiet("nebulaClouds", 0f);
                Debug.LogWarning("Settings: the last start never reached the main menu: Skies back to Original, Nebula clouds off");
            }
            PlayerPrefs.SetInt(Prefix + StartupKey, 1);
            PlayerPrefs.Save();
            return failed;
        }
        /// <summary>The main menu has been up a while: this start worked (GuardStartup).</summary>
        public static void StartupReached()
        {
            if (PlayerPrefs.GetInt(Prefix + StartupKey, 0) == 0) return;
            PlayerPrefs.SetInt(Prefix + StartupKey, 0);
            PlayerPrefs.Save();
        }
        /// <summary>The dev remote (UI.DevRemote): an option as stored under its key (NaN: never set, its default).</summary>
        public static float Raw(string key) => PlayerPrefs.HasKey(Prefix + key) ? PlayerPrefs.GetFloat(Prefix + key) : float.NaN;
        /// <summary>The dev remote: stores an option by its key, past the Graphics tab's staging, and tells the game.</summary>
        public static void SetRaw(string key, float value) { WriteQuiet(key, value); PlayerPrefs.Save(); RaiseChanged(); }
        static void Set(string key, float value, bool force = false)
        {
            if (StagedNow) { Stage(key, value); return; }
            if (!force && Mathf.Approximately(PlayerPrefs.GetFloat(Prefix + key, float.NaN), value)) return;
            SetQuiet(key, value);
            if (ExperiencePresets.Contains(true, key)) SetQuiet("cosmeticExperienceCustom", 1f);
            if (ExperiencePresets.Contains(false, key)) SetQuiet("gameplayExperienceCustom", 1f);
            PlayerPrefs.Save();
            RaiseChanged();
        }
    }
}
