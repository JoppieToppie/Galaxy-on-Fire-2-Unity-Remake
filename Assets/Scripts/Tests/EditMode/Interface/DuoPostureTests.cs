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
        [Test] public void HorizontalCreaseUsesTopViewport() { using var prefs = new DataUiTestKit.PrefsSnapshot(); Settings.FoldAwareLayout = true; try { DuoPosture.SimulationEnabled = true; DuoPosture.SimulationHorizontal = true; var s = DuoPosture.Current; var top = FoldAwareLayout.CameraViewport(new Rect(0, 0, 1878, 2670), s); Assert.Greater(top.y, 0); Assert.Less(top.height, 2670); } finally { DuoPosture.SimulationEnabled = false; } }
        [Test] public void PlacementMovesOutOfCrease() { using var prefs = new DataUiTestKit.PrefsSnapshot(); Settings.FoldAwareLayout = true; try { DuoPosture.SimulationEnabled = true; DuoPosture.SimulationHorizontal = false; var s = DuoPosture.Current; var moved = FoldAwareLayout.Avoid(new Rect(Screen.width * .5f - 100, 200, 200, 200), new Rect(0, 0, Screen.width, Screen.height), s); Assert.IsFalse(moved.Overlaps(s.Division)); } finally { DuoPosture.SimulationEnabled = false; } }
        [Test] public void DefaultsAreEnabledOnIos() { using var prefs = new DataUiTestKit.PrefsSnapshot(); Settings.OverrideIosDefaults(true); Settings.OverrideAndroidDefaults(false); try { PlayerPrefs.DeleteKey("gof2.foldAwareLayout"); PlayerPrefs.DeleteKey("gof2.adaptToHeat"); DataUiTestKit.ClearSettingsCache(); Assert.IsTrue(Settings.FoldAwareLayout); Assert.IsTrue(Settings.AdaptToHeat); } finally { Settings.OverrideIosDefaults(null); Settings.OverrideAndroidDefaults(null); } }
        [Test] public void HeatStepsQualityBeforeCapAndPreservesLowerCap() { int q = 1, cap = 30, preset = Settings.PresetMedium; Assert.AreEqual(1, DuoHeatResponse.StepDown(2, cap, ref q, ref cap, ref preset)); Assert.AreEqual(2, q); Assert.AreEqual(30, cap); }
        [Test] public void HeatNeverStepsCustomUp()
        {
            int q = 4, cap = 60, preset = Settings.PresetCustom; float scale = 0.5f;
            Assert.AreEqual(DuoHeatResponse.StepNone, DuoHeatResponse.StepDown(2, cap, true, ref q, ref scale, ref cap, ref preset));
            Assert.AreEqual(Settings.PresetCustom, preset);
        }
        [Test] public void HeatStepsRenderScaleForSpatialUpscalers()
        {
            int q = 1, cap = 60, preset = Settings.PresetMedium; float scale = 0.8f;
            Assert.AreEqual(DuoHeatResponse.StepScale, DuoHeatResponse.StepDown(2, cap, false, ref q, ref scale, ref cap, ref preset));
            Assert.AreEqual(0.7f, scale, 1e-4f);
            Assert.AreEqual(1, q);
        }
        [Test] public void CoolingUndoesEachStepButKeepsThePlayersChange()
        {
            using var prefs = new DataUiTestKit.PrefsSnapshot();
            Settings.OverrideIosDefaults(true); Settings.OverrideAndroidDefaults(false);
            DuoHeatResponse.ResetSteps();
            try
            {
                Settings.ApplyPreset(Settings.PresetMedium);
                Settings.FrameRate = FrameRate.Fps120;
                for (int i = 0; i < 3; i++) Assert.IsTrue(DuoHeatResponse.ApplyStep(2, false));   // 0.8 -> 0.5
                Assert.AreEqual(0.5f, Settings.RenderScale, 1e-4f);
                Assert.IsTrue(DuoHeatResponse.ApplyStep(2, false));
                Assert.AreEqual(FrameRate.Fps60, Settings.FrameRate);
                Assert.IsFalse(DuoHeatResponse.ApplyStep(2, false), "a mix of options (Custom) isn't stepped to another preset");
                Settings.FrameRate = FrameRate.Fps30;   // the player's own choice meanwhile
                Assert.IsTrue(DuoHeatResponse.RestoreLatest());
                Assert.AreEqual(FrameRate.Fps30, Settings.FrameRate);
                Assert.IsTrue(DuoHeatResponse.RestoreLatest());
                Assert.AreEqual(0.6f, Settings.RenderScale, 1e-4f);
                while (DuoHeatResponse.RestoreLatest()) { }
                Assert.AreEqual(0.8f, Settings.RenderScale, 1e-4f);
                Assert.AreEqual(0, DuoHeatResponse.StepsTaken);
            }
            finally { DuoHeatResponse.ResetSteps(); Settings.OverrideIosDefaults(null); Settings.OverrideAndroidDefaults(null); }
        }
        [Test] public void APresetStepIsUndoneAsAWhole()
        {
            using var prefs = new DataUiTestKit.PrefsSnapshot();
            Settings.OverrideIosDefaults(true); Settings.OverrideAndroidDefaults(false);
            DuoHeatResponse.ResetSteps();
            try
            {
                Settings.ApplyPreset(Settings.PresetMedium);
                Settings.FrameRate = FrameRate.Fps60;
                Settings.UpscalerQuality = 4;
                Assert.IsTrue(DuoHeatResponse.ApplyStep(2, true));
                Assert.AreEqual(Settings.PresetValue(Settings.PresetLow, "renderScale"), Settings.RenderScale, 1e-4f);
                Assert.IsTrue(DuoHeatResponse.RestoreLatest());
                foreach (var key in new[] { "renderScale", "bloomStyle", "lensFlare" })
                    Assert.AreEqual(Settings.PresetValue(Settings.PresetMedium, key), key == "renderScale" ? Settings.RenderScale
                        : key == "bloomStyle" ? Settings.BloomStyle : Settings.LensFlare ? 1f : 0f, 1e-4f, key);
            }
            finally { DuoHeatResponse.ResetSteps(); Settings.OverrideIosDefaults(null); Settings.OverrideAndroidDefaults(null); }
        }
        [Test] public void HeatEventuallyUsesSixtyCap() { int q = 4, cap = 120, preset = Settings.PresetMedium; Assert.AreEqual(2, DuoHeatResponse.StepDown(2, cap, ref q, ref cap, ref preset)); Assert.AreEqual(60, cap); }
    }
}
