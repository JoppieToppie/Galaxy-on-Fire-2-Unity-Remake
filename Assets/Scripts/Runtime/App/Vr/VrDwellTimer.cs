using UnityEngine;

namespace GoF2Remake.Vr
{
    public sealed class VrDwellTimer
    {
        public float Progress { get; private set; }

        public bool Update(bool hovered, float deltaTime, float seconds)
        {
            if (!hovered || seconds <= 0f) { Progress = 0f; return false; }
            Progress += Mathf.Max(0f, deltaTime) / seconds;
            if (Progress < 1f) return false;
            Progress -= 1f;
            return true;
        }
    }
}
