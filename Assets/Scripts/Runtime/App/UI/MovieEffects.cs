// MovieEffects.cs
// Movie mode's effect keys (asked for 2026-12-02: "can effects also be turned on and off and changed over time on the
// timeline?"; docs/notes/event-graphs.md "Movie mode"): what of the photo tools' look (UI.PhotoSettings) a
// MovieEffectKey holds, in the file's order. Capture takes the look now into a key; Apply puts the timeline's look at
// a time (MovieTimeline.EffectAt: numbers blend between keys, modes switch at a key) onto the photo settings.
// Not in a key: the lens (field of view, roll, focus: the camera keys have those), the shutter and the photo's frame,
// guides and size.
// The camera shake ("also add camera shake and intensity via timeline") is a key's last number, 0..1: not a photo
// setting, typed in the key's inspector; Movie mode turns the camera by ShakeTurn after placing it.

using System;
using GoF2Remake.Events;
using UnityEngine;

namespace GoF2Remake.UI
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class MovieEffects
    {
        /// <summary>The camera shake the keys give now, 0..1 (Apply; 0 without effect keys).</summary>
        public static float Shake;
        /// <summary>The shake's place in a key's values.</summary>
        public const int ShakeIndex = 15;
        /// <summary>A full shake's turn (degrees up / down and sideways, half of it in roll) and its pace (noise steps a second).</summary>
        const float ShakeDegrees = 3f, ShakePace = 7f;

        // Append only: a movie's keys store the values by their place here (a key with fewer leaves the rest alone).
        static readonly (Func<float> get, Action<float> set)[] Values =
        {
            (() => PhotoSettings.Exposure, v => PhotoSettings.Exposure = v),
            (() => PhotoSettings.Contrast, v => PhotoSettings.Contrast = v),
            (() => PhotoSettings.Saturation, v => PhotoSettings.Saturation = v),
            (() => PhotoSettings.Vignette, v => PhotoSettings.Vignette = v),
            (() => PhotoSettings.Grain, v => PhotoSettings.Grain = v),
            (() => PhotoSettings.Temperature, v => PhotoSettings.Temperature = v),
            (() => PhotoSettings.Tint, v => PhotoSettings.Tint = v),
            (() => PhotoSettings.Fade, v => PhotoSettings.Fade = v),
            (() => PhotoSettings.Shadows, v => PhotoSettings.Shadows = v),
            (() => PhotoSettings.Highlights, v => PhotoSettings.Highlights = v),
            (() => PhotoSettings.Hue, v => PhotoSettings.Hue = v),
            (() => PhotoSettings.Aberration, v => PhotoSettings.Aberration = v),
            (() => PhotoSettings.Distortion, v => PhotoSettings.Distortion = v),
            (() => PhotoSettings.Blur, v => PhotoSettings.Blur = v),
            (() => PhotoSettings.BloomAmount, v => PhotoSettings.BloomAmount = v),
            (() => Shake, v => Shake = Mathf.Clamp01(v)),   // ShakeIndex
        };

        // (count: a hand-edited file's number outside the enum is clamped)
        static readonly (Func<int> get, Action<int> set, int count)[] Modes =
        {
            (() => (int)PhotoSettings.Look, v => PhotoSettings.Look = (PhotoSettings.LookMode)v, Enum.GetValues(typeof(PhotoSettings.LookMode)).Length),
            (() => (int)PhotoSettings.Dof, v => PhotoSettings.Dof = (PhotoSettings.DofMode)v, Enum.GetValues(typeof(PhotoSettings.DofMode)).Length),
            (() => (int)PhotoSettings.Bloom, v => PhotoSettings.Bloom = (PhotoSettings.BloomMode)v, Enum.GetValues(typeof(PhotoSettings.BloomMode)).Length),
            (() => (int)PhotoSettings.Flare, v => PhotoSettings.Flare = (PhotoSettings.FlareMode)v, Enum.GetValues(typeof(PhotoSettings.FlareMode)).Length),
        };

        /// <summary>The numbers' and the modes' names, in the keys' order, for the AI tools' JSON (UI.MovieJson).</summary>
        public static readonly string[] ValueNames = { "exposure", "contrast", "saturation", "vignette", "grain", "temperature", "tint", "fade", "shadows",
                                                       "highlights", "hue", "aberration", "distortion", "blur", "bloom", "shake" };
        public static readonly string[] ModeNames = { "look", "depthOfField", "bloomMode", "flare" };
        static readonly Type[] ModeTypes = { typeof(PhotoSettings.LookMode), typeof(PhotoSettings.DofMode), typeof(PhotoSettings.BloomMode), typeof(PhotoSettings.FlareMode) };
        public static string[] ModeChoices(int mode) => Enum.GetNames(ModeTypes[mode]);

        static readonly float[] values = new float[Values.Length];
        static readonly int[] modes = new int[Modes.Length];

        /// <summary>The look of the picture now into 'key'. Its shake stays the key's own (typed, not part of a look); a new
        /// key has the shake the timeline gives here.</summary>
        public static void Capture(MovieEffectKey key)
        {
            bool had = key.values.Length > ShakeIndex;
            float shake = ShakeOf(key);
            key.values = Array.ConvertAll(Values, v => v.get());
            key.modes = Array.ConvertAll(Modes, m => m.get());
            if (had) key.values[ShakeIndex] = shake;
        }

        public static float ShakeOf(MovieEffectKey key) => key.values.Length > ShakeIndex ? key.values[ShakeIndex] : 0f;

        /// <summary>(a key made before the shake: one number longer)</summary>
        public static void SetShake(MovieEffectKey key, float shake)
        {
            if (key.values.Length <= ShakeIndex)
            {
                int start = key.values.Length;
                Array.Resize(ref key.values, ShakeIndex + 1);
                for (int i = start; i < ShakeIndex; i++) key.values[i] = Values[i].get();
            }
            key.values[ShakeIndex] = Mathf.Clamp01(shake);
        }

        /// <summary>The movie's look at 't' onto the photo settings. False: it has no effect keys, the look stays as set.</summary>
        public static bool Apply(MovieTimeline movie, float t)
        {
            Shake = 0f;   // (not a setting that stays: keys without one don't shake)
            if (movie.effects.Count == 0) return false;
            for (int i = 0; i < values.Length; i++) values[i] = Values[i].get();
            for (int i = 0; i < modes.Length; i++) modes[i] = Modes[i].get();
            movie.EffectAt(t, values, modes);
            for (int i = 0; i < values.Length; i++) Values[i].set(values[i]);
            for (int i = 0; i < modes.Length; i++) Modes[i].set(Mathf.Clamp(modes[i], 0, Modes[i].count - 1));
            return true;
        }

        /// <summary>The camera's turn for a shake of 'amount' (0..1) at clip time 't': smooth noise by the clip's time, so
        /// every take of a movie shakes the same way and a still frame stands still.</summary>
        public static Quaternion ShakeTurn(float amount, float t)
        {
            if (amount <= 0f) return Quaternion.identity;
            float a = Mathf.Clamp01(amount) * ShakeDegrees;
            float N(float lane) => (Mathf.PerlinNoise(t * ShakePace, lane) - 0.5f) * 2f;
            return Quaternion.Euler(N(11.3f) * a, N(47.7f) * a, N(83.1f) * a * 0.5f);
        }
    }
}
