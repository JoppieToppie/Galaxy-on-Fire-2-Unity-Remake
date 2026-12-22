using NUnit.Framework;
using UnityEngine;
using GoF2Remake.Data;

namespace GoF2Remake.Tests
{
    public sealed class DuoPostureTests
    {
        [Test] public void NonIosIsFlat() { DuoPosture.SimulationEnabled = false; Assert.IsFalse(DuoPosture.Current.HasDivision); Assert.AreEqual(DuoThermalState.Nominal, DuoPosture.Current.Thermal); }
        [Test] public void UIKitPointsConvertToUnityPixelsWithYFlip() { var r = DuoPosture.ConvertUIKitRect(new Rect(10, 20, 30, 40), 3, 100); Assert.AreEqual(new Rect(30, 120, 90, 120), r); }
        [Test] public void SimulationHasBothRegions() { DuoPosture.SimulationEnabled = true; DuoPosture.SimulationHorizontal = false; var s = DuoPosture.Current; Assert.IsTrue(s.HasDivision && s.HasOcclusion); Assert.IsFalse(s.HorizontalCrease); DuoPosture.SimulationEnabled = false; }
        [Test] public void HorizontalCreaseUsesTopViewport() { DuoPosture.SimulationEnabled = true; DuoPosture.SimulationHorizontal = true; var s = DuoPosture.Current; var top = FoldAwareLayout.CameraViewport(new Rect(0, 0, 1878, 2670), s); Assert.Greater(top.y, 0); Assert.Less(top.height, 2670); DuoPosture.SimulationEnabled = false; }
        [Test] public void PlacementMovesOutOfCrease() { DuoPosture.SimulationEnabled = true; DuoPosture.SimulationHorizontal = false; var s = DuoPosture.Current; var moved = FoldAwareLayout.Avoid(new Rect(Screen.width * .5f - 100, 200, 200, 200), new Rect(0, 0, Screen.width, Screen.height), s); Assert.IsFalse(moved.Overlaps(s.Division)); DuoPosture.SimulationEnabled = false; }
        [Test] public void DefaultsAreEnabledOnIos() { Settings.OverrideIosDefaults(true); Settings.OverrideAndroidDefaults(false); PlayerPrefs.DeleteKey("gof2.foldAwareLayout"); PlayerPrefs.DeleteKey("gof2.adaptToHeat"); Assert.IsTrue(Settings.FoldAwareLayout); Assert.IsTrue(Settings.AdaptToHeat); Settings.OverrideIosDefaults(null); Settings.OverrideAndroidDefaults(null); }
        [Test] public void HeatStepsQualityBeforeCapAndPreservesLowerCap() { int q = 1, cap = 30, preset = Settings.PresetMedium; Assert.AreEqual(1, DuoHeatResponse.StepDown(2, cap, ref q, ref cap, ref preset)); Assert.AreEqual(2, q); Assert.AreEqual(30, cap); }
        [Test] public void HeatEventuallyUsesSixtyCap() { int q = 4, cap = 120, preset = Settings.PresetMedium; Assert.AreEqual(2, DuoHeatResponse.StepDown(2, cap, ref q, ref cap, ref preset)); Assert.AreEqual(60, cap); }
    }
}
