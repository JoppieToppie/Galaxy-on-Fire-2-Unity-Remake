using System.Collections.Generic;
using System.IO;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.UI;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes01Tests : SandboxTest
    {
        [Test]
        public void TypedCreditsPreserveIntegerPrecision()
        {
            long before = Session.Credits;
            try
            {
                var row = CheatsCatalog.CreditRow();
                Assert.AreEqual("saveEdCredits", row.id);
                Assert.IsTrue(row.setTyped("16777217"));
                Assert.AreEqual(16777217L, Session.Credits);
                Assert.AreEqual("16777217", row.format(row.get()));
                Assert.IsFalse(row.setTyped("1.5"));
                Assert.IsTrue(row.setTyped("9999999999"));
                Assert.AreEqual(1000000000L, Session.Credits);
            }
            finally { Session.Credits = before; }
        }

        [Test]
        public void RenameChecksForOrphanSidecarsBeforeMoving()
        {
            string path = ClipLibrary.NewPath("Review");
            File.WriteAllBytes(path, new byte[16]);
            Directory.CreateDirectory(ClipLibrary.ThumbFolder);
            File.WriteAllText(Path.Combine(ClipLibrary.ThumbFolder, "occupied.json"), "{}");
            var clip = new ClipLibrary.Clip { name = Path.GetFileNameWithoutExtension(path), path = path };
            Assert.NotNull(ClipLibrary.Rename(clip, "occupied"));
            Assert.AreEqual(path, clip.path);
            Assert.IsTrue(File.Exists(path));
        }

        [Test]
        public void CleanupRetryLeavesReplacementClipAlone()
        {
            string path = ClipLibrary.NewPath("Review");
            var clip = new ClipLibrary.Clip { name = Path.GetFileNameWithoutExtension(path), path = path };
            Directory.CreateDirectory(ClipLibrary.ThumbFolder);
            string info = Path.Combine(ClipLibrary.ThumbFolder, clip.name + ".json");
            File.WriteAllText(info, "{}");
            Assert.IsTrue(ClipLibrary.DeleteSidecars(clip));
            Assert.IsFalse(File.Exists(info));

            File.WriteAllBytes(path, new byte[16]);
            File.WriteAllText(info, "{}");
            Assert.IsTrue(ClipLibrary.DeleteSidecars(clip));
            Assert.IsTrue(File.Exists(path));
            Assert.IsTrue(File.Exists(info));
        }

        [Test]
        public void InvalidDurationIsBlank()
        {
            foreach (float seconds in new[] { 1e20f, float.PositiveInfinity, float.NegativeInfinity, float.NaN })
                Assert.AreEqual("", ClipLibrary.Duration(seconds));
        }

        [Test]
        public void CombatViewHasNoReplacementCharacters()
        {
            string path = Path.Combine(Application.dataPath, "Scripts/Runtime/App/UI/CombatView.cs");
            StringAssert.DoesNotContain("\uFFFD", File.ReadAllText(path));
        }

        [Test]
        public void DiscordTruncationKeepsSurrogatePairsWhole()
        {
            string result = DiscordPresence.Fit(new string('a', 126) + "\U0001F680tail");
            Assert.AreEqual(new string('a', 126) + "…", result);
        }

        [Test]
        public void PlateNameIgnoresHullAndTrailingOrder()
        {
            Assert.AreEqual("Pirate", FlightHud.PlateName("Pirate 85% · Escorting"));
            Assert.AreEqual("Pirate", FlightHud.PlateName("Pirate 84% · Escorting"));
        }

        [Test]
        public void RestartAndQuitStartOneWorker()
        {
            var type = typeof(GamePatcher);
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            var scheduled = type.GetField("applyOnQuit", flags);
            var launched = type.GetField("applyStarted", flags);
            bool wasScheduled = (bool)scheduled.GetValue(null), wasLaunched = (bool)launched.GetValue(null);
            var state = GamePatcher.State;
            var install = GamePatcher.Install;
            string dir = GamePatcher.TestInstallDir, apk = GamePatcher.TestApkPath;
            var launcher = GamePatcher.TestApply;
            var calls = new List<bool>();
            try
            {
                GamePatcher.TestApply = calls.Add;
                GamePatcher.TestInstallDir = Path.GetTempPath();
                GamePatcher.TestApkPath = null;
                launched.SetValue(null, false);
                type.GetProperty("Install").SetValue(null, new PatchInstall(GamePatcher.TestInstallDir, new PatchManifest { chunks = new PatchChunk[0] }));
                type.GetProperty("State").SetValue(null, GamePatcher.Phase.Staged);
                GamePatcher.ApplyOnQuit();
                Assert.IsTrue((bool)scheduled.GetValue(null));
                Assert.IsTrue(GamePatcher.StartApply(true));
                GamePatcher.OnQuitting();
                CollectionAssert.AreEqual(new[] { true }, calls);
            }
            finally
            {
                if (!wasScheduled) Application.quitting -= GamePatcher.OnQuitting;
                scheduled.SetValue(null, wasScheduled);
                launched.SetValue(null, wasLaunched);
                type.GetProperty("State").SetValue(null, state);
                type.GetProperty("Install").SetValue(null, install);
                GamePatcher.TestInstallDir = dir;
                GamePatcher.TestApkPath = apk;
                GamePatcher.TestApply = launcher;
            }
        }

        [Test]
        public void SmallTalkUsesEveryEligibleLineBeforeRepeating()
        {
            var old = Random.state;
            try
            {
                Random.InitState(1);
                var agent = new Agent { race = 1, male = false };
                var chat = new LoungeChat(null, agent, 0, new HashSet<int>());
                var seen = new HashSet<int>();
                for (int i = 0; i < 21; i++)
                {
                    int line = chat.PickSmallTalk(agent);
                    Assert.AreNotEqual(833, line);
                    Assert.AreNotEqual(836, line);
                    if (i < 19) Assert.IsTrue(seen.Add(line));
                }
            }
            finally { Random.state = old; }
        }
    }
}
