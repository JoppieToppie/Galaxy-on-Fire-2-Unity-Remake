using System.Collections;
using System.IO;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.UI;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ReviewFixes28Tests : SandboxTest
    {
        [Test]
        public void RemovingAFontEvictsItsPathBeforeReinstall()
        {
            using var saved = new SettingsScope<string>(() => Settings.UiFont, v => Settings.UiFont = v);
            Directory.CreateDirectory(UiFont.Folder);
            string path = Path.Combine(UiFont.Folder, "replacement.ttf");
            File.WriteAllBytes(path, new byte[0]);
            var assets = (IDictionary)typeof(UiFont).GetField("assets", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            string key = UiFont.FilePrefix + path;
            assets.Add(key, null);
            try
            {
                Settings.UiFont = UiFont.FilePrefix + Path.GetFileName(path);
                UiFont.RemoveCurrent();
                Assert.IsFalse(assets.Contains(key));
                Assert.IsFalse(File.Exists(path));
            }
            finally { assets.Remove(key); }
        }

        [Test]
        public void HandheldTextUsesThePhysicalSizeThreshold()
        {
            Assert.IsTrue(UiLayout.Large(0.741f, UiLayout.Device.Handheld, 215f));
            Assert.IsFalse(UiLayout.Large(1f, UiLayout.Device.Handheld, 215f));
        }
    }
}
