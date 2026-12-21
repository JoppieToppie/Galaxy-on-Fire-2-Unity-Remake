using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace GoF2Remake.Vr
{
    /// <summary>Applies the optional XR display foveation level without assuming a runtime supports it.</summary>
    public sealed class VrFoveation : MonoBehaviour
    {
        static readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        public static bool Available { get; private set; }

        void Update()
        {
            SubsystemManager.GetSubsystems(displays);
            Available = false;
            // The GPU / platform's foveation support (Vulkan fragment density maps, Metal rasterization rates, ...); the
            // XR display applies the level only where the runtime's provider takes it.
            if (SystemInfo.foveatedRenderingCaps == UnityEngine.Rendering.FoveatedRenderingCaps.None) return;
            foreach (var display in displays)
            {
                if (display == null || !display.running) continue;
                Available = true;
                display.foveatedRenderingLevel = Mathf.Clamp01(GoF2Remake.Data.Settings.VrFoveation / 3f);
                display.foveatedRenderingFlags = VrEyeGaze.Current != null && VrEyeGaze.Current.IsTracked
                    ? XRDisplaySubsystem.FoveatedRenderingFlags.GazeAllowed
                    : XRDisplaySubsystem.FoveatedRenderingFlags.None;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Available = false;
    }
}
