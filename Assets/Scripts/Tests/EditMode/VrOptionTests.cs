using GoF2Remake.Data;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public sealed class VrOptionTests
    {
        [Test]
        public void EyeOptionsDefaultToSafeFallbacksAndRoundTrip()
        {
            using var prefs = new DataUiTestKit.PrefsSnapshot();
            Settings.Reset(new[] { "vrPointWith", "vrDwellTime", "vrTargetWithEyes", "vrAimWithEyes", "vrFoveation" });
            Assert.AreEqual(Settings.VrPointController, Settings.VrPointWith);
            Assert.AreEqual(1.2f, Settings.VrDwellTime);
            Assert.IsFalse(Settings.VrTargetWithEyes);
            Assert.IsFalse(Settings.VrAimWithEyes);
            Assert.AreEqual(Settings.VrFoveationOff, Settings.VrFoveation);
            Settings.VrPointWith = Settings.VrPointEyesDwell;
            Settings.VrDwellTime = 2f;
            Settings.VrTargetWithEyes = true;
            Settings.VrAimWithEyes = true;
            Settings.VrFoveation = Settings.VrFoveationHigh;
            DataUiTestKit.ClearSettingsCache();
            Assert.AreEqual(Settings.VrPointEyesDwell, Settings.VrPointWith);
            Assert.AreEqual(2f, Settings.VrDwellTime);
            Assert.IsTrue(Settings.VrTargetWithEyes && Settings.VrAimWithEyes);
            Assert.AreEqual(Settings.VrFoveationHigh, Settings.VrFoveation);
        }
    }
}
