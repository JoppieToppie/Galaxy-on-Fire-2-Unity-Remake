#if NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
using Unity.Mathematics;

namespace Unity.Netcode
{
    internal static class Physics2DMath
    {
        // Writing a 2D body pose resets its sleep timer, so poses are only written when they differ by more than
        // snapshot quantization noise (1mm at the default Quantization=1000) plus quaternion->angle roundtrip error.
        // Below these thresholds the transform and the body are considered to agree.
        public const float PositionWriteEpsilon = 0.002f;
        public const float RotationWriteEpsilonDegrees = 0.02f;

        public static bool PoseDiffers(UnityEngine.Vector2 positionA, float degreesA, UnityEngine.Vector2 positionB, float degreesB)
        {
            return (positionA - positionB).sqrMagnitude > PositionWriteEpsilon * PositionWriteEpsilon ||
                math.abs(UnityEngine.Mathf.DeltaAngle(degreesA, degreesB)) > RotationWriteEpsilonDegrees;
        }

        // 2D content rotates around Z only, so the quaternion collapses to a single angle.
        public static float ToAngle2DDegrees(quaternion rotation)
        {
            var q = rotation.value;
            return math.degrees(math.atan2(2f * (q.w * q.z + q.x * q.y), 1f - 2f * (q.y * q.y + q.z * q.z)));
        }
    }
}
#endif // NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
