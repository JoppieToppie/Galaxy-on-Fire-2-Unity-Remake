using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace GoF2Remake.Data
{
    public enum DuoHingeStatus { Closed, PartiallyOpen, FullyOpen }
    public enum DuoThermalState { Nominal, Fair, Serious, Critical }

    public readonly struct DuoPostureState
    {
        public readonly Rect Division, Occlusion;
        public readonly bool HasDivision, HasOcclusion;
        public readonly DuoHingeStatus Hinge;
        public readonly float HingeAngle;
        public readonly DuoThermalState Thermal;
        public DuoPostureState(Rect division, Rect occlusion, bool hasDivision, bool hasOcclusion,
            DuoHingeStatus hinge, float angle, DuoThermalState thermal)
        { Division = division; Occlusion = occlusion; HasDivision = hasDivision; HasOcclusion = hasOcclusion; Hinge = hinge; HingeAngle = angle; Thermal = thermal; }
        public bool Folded => Hinge != DuoHingeStatus.FullyOpen || HasDivision;
        public bool HorizontalCrease => HasDivision && Division.width > Division.height;
    }

    public static class DuoPosture
    {
        public static Rect ConvertUIKitRect(Rect points, float scale, float viewHeightPoints) =>
            new Rect(points.x * scale, (viewHeightPoints - points.y - points.height) * scale, points.width * scale, points.height * scale);
        const string SimKey = "gof2.duo.simulation";
        [StructLayout(LayoutKind.Sequential)] struct NativeRect { public float x, y, width, height; }
        [StructLayout(LayoutKind.Sequential)] struct NativeState { public NativeRect division, occlusion; public int hasDivision, hasOcclusion, hinge; public float hingeAngle; public int thermal; }
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern NativeState GoF2DuoPosture_Read();
#endif
        public static bool SimulationEnabled { get => PlayerPrefs.GetInt(SimKey, 0) != 0; set { PlayerPrefs.SetInt(SimKey, value ? 1 : 0); } }
        public static bool SimulationHorizontal { get => PlayerPrefs.GetInt(SimKey + ".horizontal", 0) != 0; set { PlayerPrefs.SetInt(SimKey + ".horizontal", value ? 1 : 0); } }
        public static DuoPostureState Current
        {
            get
            {
                if (SimulationEnabled) return Simulated();
#if UNITY_IOS && !UNITY_EDITOR
                var n = GoF2DuoPosture_Read();
                return new DuoPostureState(ToRect(n.division), ToRect(n.occlusion), n.hasDivision != 0, n.hasOcclusion != 0,
                    (DuoHingeStatus)Mathf.Clamp(n.hinge, 0, 2), n.hingeAngle, (DuoThermalState)Mathf.Clamp(n.thermal, 0, 3));
#else
                return new DuoPostureState(Rect.zero, Rect.zero, false, false, DuoHingeStatus.FullyOpen, 0, DuoThermalState.Nominal);
#endif
            }
        }
        static Rect ToRect(NativeRect r) => new Rect(r.x, r.y, r.width, r.height);
        static DuoPostureState Simulated()
        {
            float w = Screen.width, h = Screen.height, band = Mathf.Max(24f, Mathf.Min(w, h) * .035f);
            var crease = SimulationHorizontal ? new Rect(0, (h - band) * .5f, w, band) : new Rect((w - band) * .5f, 0, band, h);
            var notch = new Rect(w * .46f, h - Mathf.Min(h * .06f, 120f), w * .08f, Mathf.Min(h * .025f, 50f));
            return new DuoPostureState(crease, notch, true, true, DuoHingeStatus.PartiallyOpen, 90, DuoThermalState.Nominal);
        }
        public static int Revision => Current.GetHashCode();
    }
}
