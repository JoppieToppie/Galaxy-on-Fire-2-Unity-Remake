using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace GoF2Remake.Vr
{
    /// <summary>Filtering policy for the optional OpenXR eye-gaze pose.</summary>
    public sealed class VrEyeGaze : MonoBehaviour
    {
        public const int BlinkHoldFrames = 4;
        public const float SaccadeDegrees = 8f;
        public const float SmoothingResponse = 22f;

        public static VrEyeGaze Current { get; private set; }

        EyeGazeFilter filter = new EyeGazeFilter();
        readonly System.Collections.Generic.List<InputDevice> devices = new System.Collections.Generic.List<InputDevice>();

        public bool IsTracked { get; private set; }
        public Ray GazeRay { get; private set; }
        public Vector3 Position => GazeRay.origin;
        public Vector3 Direction => GazeRay.direction;

        void Awake() => Current = this;

        void OnDestroy()
        {
            if (Current == this) { Current = null; GoF2Remake.Data.VrFlags.GazeTracked = false; }
        }

        void Update()
        {
            if (!VrMode.Headset)
            {
                IsTracked = false;
                GoF2Remake.Data.VrFlags.GazeTracked = false;
                return;
            }

            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.EyeTracking, devices);
            bool tracked = false;
            Vector3 position = default;
            Quaternion rotation = Quaternion.identity;
            foreach (var device in devices)
            {
                if (device.TryGetFeatureValue(CommonUsages.isTracked, out bool isTracked) && !isTracked) continue;
                if (!device.TryGetFeatureValue(EyeTrackingUsages.gazePosition, out position)
                    || !device.TryGetFeatureValue(EyeTrackingUsages.gazeRotation, out rotation)) continue;
                tracked = true;
                break;
            }

            var sample = filter.Update(new Pose(position, rotation), tracked, Time.unscaledDeltaTime);
            IsTracked = sample.tracked;
            if (IsTracked)
            {
                var space = VrRig.Current != null ? VrRig.Current.TrackingSpace : transform;
                GazeRay = new Ray(space.TransformPoint(sample.pose.position), space.rotation * sample.pose.rotation * Vector3.forward);
            }
            GoF2Remake.Data.VrFlags.GazeTracked = IsTracked;
            GoF2Remake.Data.VrFlags.GazeRay = GazeRay;
        }

        /// <summary>Pure filter used by the runtime source and EditMode tests.</summary>
        public sealed class EyeGazeFilter
        {
            Pose previous;
            bool hasPrevious;
            int lostFrames;

            public FilteredPose Update(Pose input, bool tracked, float deltaTime)
            {
                if (!tracked)
                {
                    if (!hasPrevious || ++lostFrames > BlinkHoldFrames)
                        return new FilteredPose(previous, false);
                    return new FilteredPose(previous, true);
                }

                lostFrames = 0;
                if (!hasPrevious)
                {
                    previous = input;
                    hasPrevious = true;
                    return new FilteredPose(previous, true);
                }

                float angle = Quaternion.Angle(previous.rotation, input.rotation);
                if (angle >= SaccadeDegrees)
                {
                    previous = input; // a saccade must never trail the real gaze jump
                }
                else
                {
                    float amount = 1f - Mathf.Exp(-Mathf.Max(0f, deltaTime) * SmoothingResponse);
                    previous = new Pose(Vector3.Lerp(previous.position, input.position, amount),
                                        Quaternion.Slerp(previous.rotation, input.rotation, amount));
                }
                return new FilteredPose(previous, true);
            }
        }

        public readonly struct FilteredPose
        {
            public readonly Pose pose;
            public readonly bool tracked;

            public FilteredPose(Pose pose, bool tracked)
            {
                this.pose = pose;
                this.tracked = tracked;
            }
        }
    }
}
