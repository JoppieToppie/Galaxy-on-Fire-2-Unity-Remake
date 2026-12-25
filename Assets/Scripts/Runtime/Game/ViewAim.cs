// ViewAim.cs
// Remake: the view-aim flight style (FlightStyles.ViewAim): the mouse moves a direction in the world (a blue circle on the
// HUD), and the ship's nose is steered onto it through the original's flight model (FlightModel.Step), like a pilot holding
// the stick. Plain C# so it can be tested; ShipController reads the mouse and applies it, FlightHud draws the circle.
//
// The steering per axis: the turn rate that still stops in time on the aim, sqrt(2 a e) (a = the ramp the model turns its
// rate up or down with, e = the angle left), held to the ship's top rate and, close in, to e / SettleMs so it settles without
// hunting; the stick is that rate over the top rate. The model then ramps its rate toward it (TrackAnalogInput).

using UnityEngine;

namespace GoF2Remake.Flight
{
    public static class ViewAim
    {
        /// <summary>The share of the ramp counted on for braking (below 1: a margin for the frame steps and the ramp's own
        /// integer target).</summary>
        public const float BrakeShare = 0.6f;
        /// <summary>Close to the aim the rate asked is the angle left over this time (ms): a smooth settle.</summary>
        public const float SettleMs = 140f;
        /// <summary>The most one frame's mouse move turns the aim (deg): a turn past 180 would come out the other way.</summary>
        public const float MaxFlickDeg = 90f;
        /// <summary>Below this angle (deg) the axis lets go (the model's rate decays to 0 on its own).</summary>
        public const float DoneDeg = 0.03f;

        /// <summary>One axis's stick (-1..1) to turn 'errorDeg' (signed, the way the stick's + turns) with the ship's top rate
        /// 'topDegPerMs' and ramp 'rampDegPerMs2'.</summary>
        public static float Axis(float errorDeg, float topDegPerMs, float rampDegPerMs2)
        {
            float e = Mathf.Abs(errorDeg);
            if (e < DoneDeg || topDegPerMs <= 1e-6f) return 0f;
            float rate = Mathf.Min(topDegPerMs, Mathf.Sqrt(2f * Mathf.Max(1e-6f, rampDegPerMs2) * BrakeShare * e), e / SettleMs);
            return Mathf.Sign(errorDeg) * Mathf.Clamp01(rate / topDegPerMs);
        }

        /// <summary>The aim's angles off the nose in the ship's frame (degrees): x = right of the nose, y = above it.</summary>
        public static Vector2 Offset(Quaternion shipRotation, Vector3 aimWorld)
        {
            var local = Quaternion.Inverse(shipRotation) * aimWorld;
            float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
            return new Vector2(yaw, pitch);
        }

        /// <summary>The guns turned onto 'aimWorld', yaw and pitch off the nose each held to 'reachDeg' (EVERSPACE 2's
        /// AWeaponBase::GetAimDirection: past the reach they fire along its edge, not straight ahead).</summary>
        public static Quaternion GunRotation(Quaternion shipRotation, Vector3 aimWorld, float reachDeg)
        {
            if (aimWorld.sqrMagnitude < 1e-8f) return shipRotation;
            var off = Offset(shipRotation, aimWorld);
            return shipRotation * Quaternion.Euler(-Mathf.Clamp(off.y, -reachDeg, reachDeg), Mathf.Clamp(off.x, -reachDeg, reachDeg), 0f);
        }

        /// <summary>The aim moved by the mouse ('px', screen pixels, x right, y up) at 'degPerPx', turned about the camera's
        /// up and right axes, then kept within 'maxDeg' of the nose.</summary>
        public static Vector3 Move(Vector3 aim, Vector2 px, float degPerPx, Vector3 camUp, Vector3 camRight, Vector3 nose, float maxDeg)
        {
            // A flick in one frame turns at most twice the reach (it ends on the edge anyway) and never past MaxFlickDeg: past
            // 180 deg it would wrap round and come out on the other side.
            float lim = Mathf.Min(2f * maxDeg, MaxFlickDeg);
            float yaw = Mathf.Clamp(px.x * degPerPx, -lim, lim), pitch = Mathf.Clamp(px.y * degPerPx, -lim, lim);
            var dir = Quaternion.AngleAxis(yaw, camUp) * (Quaternion.AngleAxis(-pitch, camRight) * aim);
            return Clamp(dir.normalized, nose, maxDeg);
        }

        /// <summary>'aim' kept within 'maxDeg' of 'nose'.</summary>
        public static Vector3 Clamp(Vector3 aim, Vector3 nose, float maxDeg)
        {
            if (Vector3.Angle(nose, aim) <= maxDeg) return aim;
            return Vector3.RotateTowards(nose, aim, maxDeg * Mathf.Deg2Rad, 0f).normalized;
        }
    }
}
