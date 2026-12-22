using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public sealed class VrLocalizationTests
    {
        [Test]
        public void EyeTrackingStringsExistInEveryExtraLanguage()
        {
            string root = Path.Combine(Application.dataPath, "Resources/GoF2Localization");
            string[] keys = { "vrEyeTrackingAvailable", "vrEyeTrackingUnavailable", "vrPointWith", "vrPointController", "vrPointEyes",
                "vrPointEyesDwell", "vrPointWithHelp", "vrDwellTime", "vrDwellTimeHelp", "vrTargetWithEyes", "vrTargetWithEyesHelp",
                "vrAimWithEyes", "vrAimWithEyesHelp", "vrFoveation", "vrFoveationHelp" };
            var files = Directory.GetFiles(root, "extra_*.json");
            Assert.AreEqual(13, files.Length);
            foreach (var file in files)
                foreach (var key in keys) StringAssert.Contains("\"" + key + "\"", File.ReadAllText(file), file + " missing " + key);
        }
    }
}
