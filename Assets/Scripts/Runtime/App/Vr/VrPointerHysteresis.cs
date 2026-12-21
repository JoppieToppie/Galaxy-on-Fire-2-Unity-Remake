using UnityEngine;

namespace GoF2Remake.Vr
{
    /// <summary>Small, device-independent helpers shared by the VR pointer and map selection code.</summary>
    public static class VrPointerHysteresis
    {
        /// <summary>A new target must be clearly outside the current target's hit area before it replaces it.</summary>
        public static int ResolveSelection(int current, int candidate, float distanceToCurrent, float keepRadius, float switchMargin)
        {
            if (current < 0) return candidate;
            return distanceToCurrent <= keepRadius + switchMargin ? current : candidate;
        }

        public static bool KeepSelection(float distanceToCurrent, float keepRadius, float switchMargin = 0f) =>
            distanceToCurrent <= keepRadius + switchMargin;

        /// <summary>Low-pass the controller pose so a menu hover does not follow sub-pixel hand tremor.</summary>
        public static Ray SmoothRay(Ray previous, Ray next, float deltaTime, float response = 18f)
        {
            float amount = 1f - Mathf.Exp(-Mathf.Max(0f, deltaTime) * response);
            var rotation = Quaternion.Slerp(Quaternion.LookRotation(previous.direction),
                                            Quaternion.LookRotation(next.direction), amount);
            return new Ray(Vector3.Lerp(previous.origin, next.origin, amount), rotation * Vector3.forward);
        }
    }
}
