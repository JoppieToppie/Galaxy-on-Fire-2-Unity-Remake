using UnityEngine;

namespace GoF2Remake.Vr
{
    /// <summary>Eyes + dwell: clicks once the same control has been looked at for the dwell time, then starts over (a
    /// second click needs a second full dwell). Counts seconds, not fractions, so 0.59 s + 0.01 s of 0.6 s clicks.</summary>
    public sealed class VrDwellTimer
    {
        const float Tolerance = 1e-4f;
        float elapsed;

        public float Progress { get; private set; }

        public bool Update(bool hovered, float deltaTime, float seconds)
        {
            if (!hovered || seconds <= 0f) { elapsed = 0f; Progress = 0f; return false; }
            elapsed += Mathf.Max(0f, deltaTime);
            if (elapsed + Tolerance < seconds) { Progress = elapsed / seconds; return false; }
            elapsed = 0f;
            Progress = 0f;
            return true;
        }
    }
}
