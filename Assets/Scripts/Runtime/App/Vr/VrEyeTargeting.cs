using System.Collections.Generic;
using UnityEngine;

namespace GoF2Remake.Vr
{
    /// <summary>Pure cone selection shared by VR target selection and its EditMode tests.</summary>
    public static class VrEyeTargeting
    {
        public static int PickNearestInCone(Vector3 origin, Vector3 direction, IReadOnlyList<Vector3> points, float coneDegrees)
        {
            if (points == null || direction.sqrMagnitude < 1e-8f) return -1;
            direction.Normalize();
            int picked = -1;
            float nearest = float.MaxValue;
            float cone = Mathf.Max(0f, coneDegrees);
            for (int i = 0; i < points.Count; i++)
            {
                var to = points[i] - origin;
                float distance = to.magnitude;
                if (distance <= 1e-5f || Vector3.Angle(direction, to) > cone || distance >= nearest) continue;
                nearest = distance;
                picked = i;
            }
            return picked;
        }
    }
}
