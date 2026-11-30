// RadioHiss.cs
// Remake (Data.Crew): the radio static after a crew pilot's death cry: 2.5 s of band-limited noise with crackles, fading
// out, made once in code (the original's sound banks have no static).

using UnityEngine;

namespace GoF2Remake.UI
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class RadioHiss
    {
        static AudioClip clip;

        public static AudioClip Clip
        {
            get
            {
                if (clip != null) return clip;
                const int rate = 22050;
                int n = (int)(rate * 2.5f);
                var data = new float[n];
                var rng = new System.Random(1234);
                float low = 0f, band = 0f, crackle = 0f;
                for (int i = 0; i < n; i++)
                {
                    float white = (float)rng.NextDouble() * 2f - 1f;
                    low += 0.18f * (white - low);          // a radio's narrow band: low-passed...
                    band = low - band * 0.35f;              // ...and the lowest rumble taken off
                    if (rng.Next(900) == 0) crackle = 0.9f; // now and then a crackle
                    crackle *= 0.985f;
                    float t = i / (float)n;
                    float fade = t < 0.02f ? t / 0.02f : Mathf.Pow(1f - t, 1.6f);
                    data[i] = Mathf.Clamp((band * 0.55f + crackle * white) * fade, -1f, 1f);
                }
                clip = AudioClip.Create("Radio static", n, 1, rate, false);
                clip.SetData(data, 0);
                return clip;
            }
        }
    }
}
