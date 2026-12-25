using System;
using System.Collections.Generic;
using Unity.Netcode.Hybrid;
using UnityEngine;

namespace Unity.Netcode.Editor
{
    /// <summary>Preset lists and the Score slider scale used by the GhostObject inspector.</summary>
    static class GhostObjectInspectorPresets
    {
        // Chunk state stores importance as a ushort.
        internal const int k_MaxImportance = ushort.MaxValue;
        internal const int k_ScoreSliderMax = k_MaxImportance;
        internal const int k_ScoreSliderKneeValue = 1000;
        internal const float k_ScoreSliderKneePosition = 0.75f;

        /// <summary>Maps 1..knee value to 0..knee position, and knee value..max to knee position..1, both logarithmic.</summary>
        internal static float ScoreValueToPosition(int value)
        {
            value = Math.Max(1, value);
            if (value <= k_ScoreSliderKneeValue)
                return k_ScoreSliderKneePosition * Mathf.Log(value) / Mathf.Log(k_ScoreSliderKneeValue);
            return k_ScoreSliderKneePosition + (1f - k_ScoreSliderKneePosition) * Mathf.Log((float)value / k_ScoreSliderKneeValue) / Mathf.Log((float)k_ScoreSliderMax / k_ScoreSliderKneeValue);
        }

        internal static int ScorePositionToValue(float position)
        {
            position = Mathf.Clamp01(position);
            float value;
            if (position <= k_ScoreSliderKneePosition)
                value = Mathf.Exp(position / k_ScoreSliderKneePosition * Mathf.Log(k_ScoreSliderKneeValue));
            else
                value = k_ScoreSliderKneeValue * Mathf.Exp((position - k_ScoreSliderKneePosition) / (1f - k_ScoreSliderKneePosition) * Mathf.Log((float)k_ScoreSliderMax / k_ScoreSliderKneeValue));
            return Math.Clamp(Mathf.RoundToInt(value), 1, k_MaxImportance);
        }

        /// <summary>A send rate of 0 (every snapshot) or at least the tick rate sits at the right end of the slider.</summary>
        internal static int SendRateToSliderValue(int sendRate, int tickRate)
        {
            return sendRate == 0 || sendRate >= tickRate ? tickRate : Math.Max(1, sendRate);
        }

        /// <summary>The right end of the slider stores 0, so the ghost keeps sending every snapshot if the tick rate changes.</summary>
        internal static int SliderValueToSendRate(int sliderValue, int tickRate)
        {
            return sliderValue >= tickRate ? 0 : Math.Clamp(sliderValue, 1, byte.MaxValue);
        }

        internal static List<string> BuildSendRateChoices(in ClientServerTickRate tickRate, List<int> presets)
        {
            presets.Clear();
            var choices = new List<string>();
            var networkTickRate = tickRate.NetworkTickRate;
            for (var interval = 1; interval <= networkTickRate; interval++)
            {
                if (networkTickRate % interval != 0)
                    continue;
                var sendRate = interval == 1 ? 0 : networkTickRate / interval;
                if (sendRate > byte.MaxValue)
                    continue;
                presets.Add(sendRate);
                choices.Add(GhostObjectEditor.GetSendRateText((byte)sendRate, tickRate));
            }
            return choices;
        }

        internal static List<string> BuildImportanceChoices(List<int> presets)
        {
            presets.Clear();
            var choices = new List<string>();
            foreach (var suggestion in NetcodeClientAndServerSettings.instance.CurrentImportanceSuggestions)
            {
                var preset = GetImportancePreset(suggestion);
                presets.Add(preset);
                choices.Add(FormatImportance(suggestion.Name, preset));
            }
            return choices;
        }

        internal static int GetImportancePreset(EditorImportanceSuggestion suggestion)
        {
            var hasUpperBound = suggestion.MaxValue != 0 && suggestion.MaxValue != uint.MaxValue && suggestion.MaxValue >= suggestion.MinValue;
            return (int)Mathf.Clamp(hasUpperBound ? suggestion.MaxValue : suggestion.MinValue, 1, k_MaxImportance);
        }

        internal static string FormatImportance(string name, int importance) => $"{name} ({importance})";
    }
}
