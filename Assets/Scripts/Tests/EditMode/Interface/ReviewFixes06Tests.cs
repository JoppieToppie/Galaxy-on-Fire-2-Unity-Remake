using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class ReviewFixes06Tests
    {
        static Type Tool(string name) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("GoF2Remake.EditorTools." + name)).First(t => t != null);

        static object Call(string type, string method, params object[] args) =>
            Tool(type).GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);

        static string Temp() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;

        [Test]
        public void EmbeddedRuntimeChangesFingerprint()
        {
            string root = Temp();
            try
            {
                const string name = "com.unity.netcode.gameobjects";
                File.WriteAllText(Path.Combine(root, "packages-lock.json"), "{\"dependencies\":{\"" + name + "\":{\"version\":\"file:" + name + "\"}}}");
                string folder = Directory.CreateDirectory(Path.Combine(root, name, "Runtime")).FullName;
                string file = Path.Combine(folder, "Net.cs");
                object Hash() => Call("BuildFingerprint", "ComputeFor", root, new List<string>());
                File.WriteAllText(file, "// first");
                var before = Hash();
                File.AppendAllText(file, "\n// second");
                Assert.AreNotEqual(before, Hash());
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void FailedProfileRestoresOverrides()
        {
            string root = Temp(), key = "GOF2_REVIEW_" + Guid.NewGuid().ToString("N");
            try
            {
                string path = Path.Combine(root, "request"), result = Path.Combine(root, "result");
                File.WriteAllText(result, "Succeeded");
                File.WriteAllText(path, "{\"profile\":\"Assets/" + key + ".asset\",\"env\":[\"" + key + "=1\",\"" + key + "=2\"]}");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-1));
                Call("BuildRequests", "ProcessRequest", path, result);
                Assert.IsNull(Environment.GetEnvironmentVariable(key));
                Assert.IsFalse(File.Exists(path));
                StringAssert.StartsWith("Failed", File.ReadAllText(result));
            }
            finally { Environment.SetEnvironmentVariable(key, null); Directory.Delete(root, true); }
        }

        [Test]
        public void FailedServerZipKeepsPreviousRelease()
        {
            string root = Temp();
            try
            {
                string zip = Path.Combine(root, "server.zip");
                File.WriteAllText(zip, "previous");
                Assert.Throws<TargetInvocationException>(() => Call("ServerBuild", "Zip", Path.Combine(root, "missing"), zip, "server", true));
                Assert.AreEqual("previous", File.ReadAllText(zip));
                Assert.IsEmpty(Directory.GetFiles(root, "*.part"));
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void InvalidEnvironmentNameLeavesTerminalStatus()
        {
            string root = Temp();
            try
            {
                string path = Path.Combine(root, "request"), result = Path.Combine(root, "result");
                File.WriteAllText(path, "{\"profile\":\"Assets/Missing.asset\",\"env\":[\"\\u0000bad=1\"]}");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-1));
                Call("BuildRequests", "ProcessRequest", path, result);
                StringAssert.StartsWith("Failed", File.ReadAllText(result));
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void IncompleteRequestRemainsQueued()
        {
            string root = Temp();
            try
            {
                string path = Path.Combine(root, "request");
                File.WriteAllText(path, "{");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-1));
                Call("BuildRequests", "ProcessRequest", path, Path.Combine(root, "result"));
                Assert.IsTrue(File.Exists(path));
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void LauncherKeepsQuotedValues()
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, "PASSWORD='a b'\nNAME=\"one \\\"two\\\" three\"\n");
                var launcher = Call("DedicatedServerLaunchers", "LinuxLauncher", "x");
                var text = (string)Call("DedicatedServerLaunchers", "KeepSettings", path, launcher, false);
                File.WriteAllText(path, "NAME='Alpha'Beta  # preserved\n");
                var mixed = (string)Call("DedicatedServerLaunchers", "KeepSettings", path, launcher, false);
                StringAssert.Contains("NAME='Alpha'Beta", mixed);
                StringAssert.Contains("PASSWORD='a b'", text);
                StringAssert.Contains("NAME=\"one \\\"two\\\" three\"", text);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void EnumMigrationPreservesSubtitle()
        {
            const string old = "GoF2Remake.Multiplayer.EventMathOp, Assembly-CSharp,";
            var yaml = (string)Call("EventGraphUpgrade", "FixAssemblies", "  m_Identification: " + old);
            StringAssert.StartsWith("  m_Identification: GoF2Remake.Events.EventMathOp,", yaml);
            string json = "{\"Subtitle\":\"" + old + "\",\"m_Identification\":\"" + old + "\"}";
            var result = (string)Call("EventGraphUpgrade", "FixAssemblies", json);
            StringAssert.Contains("\"Subtitle\":\"" + old + "\"", result);
            StringAssert.Contains("\"m_Identification\":\"GoF2Remake.Events.EventMathOp,", result);
        }

        [Test]
        public void ExistingStripBecomesCubemap()
        {
            string name = "Review" + Guid.NewGuid().ToString("N");
            string folder = (string)Tool("HangarCubemapCapture").GetField("OutDir", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            if (!AssetDatabase.IsValidFolder(folder)) Assert.Ignore("Reflection output folder absent");
            string path = folder + "/" + name + ".png";
            var strip = new Texture2D(96, 16);
            try
            {
                File.WriteAllBytes(path, strip.EncodeToPNG());
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureShape = TextureImporterShape.Texture2D;
                importer.SaveAndReimport();
                Call("HangarCubemapCapture", "Write", name, strip);
                Assert.AreEqual(TextureImporterShape.TextureCube, ((TextureImporter)AssetImporter.GetAtPath(path)).textureShape);
            }
            finally
            {
                if (strip != null) UnityEngine.Object.DestroyImmediate(strip);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void ShipFrameRemainsUncompressed()
        {
            string path = (string)Tool("HullIconBuilder").GetProperty("FramePath").GetValue(null);
            if (!File.Exists(path)) Assert.Ignore("Ship frame has not been generated");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression);
            Assert.IsTrue(importer.isReadable);
        }

        [Test]
        public void GestureChoicesSurviveSetup()
        {
            bool hide = PlayerSettings.iOS.hideHomeButton;
            var gestures = PlayerSettings.iOS.deferSystemGesturesMode;
            var target = UnityEditor.Build.NamedBuildTarget.iOS;
            string id = PlayerSettings.GetApplicationIdentifier(target);
            try
            {
                PlayerSettings.iOS.hideHomeButton = false;
                PlayerSettings.iOS.deferSystemGesturesMode = UnityEngine.iOS.SystemGestureDeferMode.None;
                Call("IosPlayerSetup", "Ensure");
                Assert.IsFalse(PlayerSettings.iOS.hideHomeButton);
                Assert.AreEqual(UnityEngine.iOS.SystemGestureDeferMode.None, PlayerSettings.iOS.deferSystemGesturesMode);
            }
            finally
            {
                PlayerSettings.iOS.hideHomeButton = hide;
                PlayerSettings.iOS.deferSystemGesturesMode = gestures;
                if (PlayerSettings.GetApplicationIdentifier(target) != id) PlayerSettings.SetApplicationIdentifier(target, id);
            }
        }

        [Test]
        public void PackDestinationStaysUnderAssets()
        {
            string root = Path.Combine(Path.GetTempPath(), "Game");
            Assert.IsNull(Call("PackInstaller", "AssetDestination", root, "../Game-other/a.txt"));
            Assert.IsNull(Call("PackInstaller", "AssetDestination", root, "Assets/../Assets2/file"));
            Assert.AreEqual(Path.Combine(root, "Assets", "file"), Call("PackInstaller", "AssetDestination", root, "Assets/file"));
        }

        [Test]
        public void ShaderTemplatesRequireConvertedCopy()
        {
            if (GoF2Remake.Data.GameContent.Installed) Assert.Ignore("Converted copy installed");
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Runtime Shader Templates needs a converted copy"));
            Assert.AreEqual(false, Call("RuntimeShaderTemplates", "Build"));
        }
    }
}
