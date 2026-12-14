using System;
using System.Collections.Generic;
using System.IO;
using GoF2Remake.Flight;
using GoF2Remake.UI;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes05Tests : SandboxTest
    {
        [Test]
        public void ApproachHasItsFullDurationAfterCooldown()
        {
            var f = new ChorusDogfight(() => .5f);
            var view = new ChorusDogfight.View { hullRatio = 1f };
            f.Step(100f, view);
            view.distance = 20000f;
            f.Step(4000f, view);
            for (int i = 0; i < 119; i++) f.Step(100f, view);
            Assert.AreEqual(ChorusDogfight.Mode.Approach, f.Current);
            f.Step(100f, view);
            Assert.AreEqual(ChorusDogfight.Mode.PassBy, f.Current);
        }

        [Test]
        public void SphereCentreProjectsToSurface()
        {
            var volume = CollisionVolume.Sphere(Vector3.zero, 5f);
            Assert.AreEqual(5f, volume.Project(Vector3.zero).magnitude);
        }

        [Test]
        public void CooldownConsumesWholeLargeFrame()
        {
            var c = new CruiseEncounters(new List<CruiseEncounters.Entry> { new CruiseEncounters.Entry { weight = 1 } });
            Assert.IsNotNull(c.Update(11000f, true, null, () => 0f));
            Assert.IsNull(c.Update(90000f, true, null, () => 0f));
            Assert.IsNull(c.Update(4999f, true, null, () => 0f));
            Assert.IsNotNull(c.Update(1f, true, null, () => 0f));
        }

        [Test]
        public void WeightsMaySumPastIntMax()
        {
            var a = new CruiseEncounters.Entry { weight = 1 << 30 };
            var b = new CruiseEncounters.Entry { weight = 1 << 30 };
            Assert.AreSame(b, CruiseEncounters.Pick(new[] { a, b }, null, .75f));
        }

        [Test]
        public void LaterDamageStackStartsFresh()
        {
            var d = new Debuffs();
            d.AddDot(5f, 950f);
            d.Step(1850f);
            d.AddDot(5f, 3000f);
            Assert.AreEqual(0f, d.Step(10f));
        }

        [Test]
        public void NearlyEqualSpeedsRetainShortRoot()
        {
            Assert.AreEqual(1000d / 1.999999d, Es2Aim.InterceptTime(0, 0, 1000, 0, 0, -.999999f, 1), .01);
        }

        [Test]
        public void FrostKeepsRemainder()
        {
            Assert.AreEqual(10f, Hazards.FrostStep(4990f, 20f, true, out bool frozen));
            Assert.IsTrue(frozen);
        }

        [Test]
        public void OnePointEmpRecoversAtDeadline()
        {
            var hp = new Hitpoints(100);
            hp.SetEmp(1, 1000f);
            hp.DamageEmp(1);
            hp.Update(1000f);
            Assert.IsFalse(hp.empDisabled);
            Assert.AreEqual(0f, hp.EmpElapsedMs);
        }

        [Test]
        public void WarningMayRepeatAtExpiry()
        {
            var q = new HudMessageQueue();
            q.Post("X", 0, HudMessageKind.Normal, 0f);
            q.Post("X", 0, HudMessageKind.Normal, 4f);
            q.Update(4f);
            Assert.IsTrue(q.Showing);
            Assert.AreEqual("X", q.Current.text);
        }

        [Test]
        public void DodgeTravelIsFrameIndependent()
        {
            float Travel(float dt)
            {
                var maneuver = new Maneuver();
                maneuver.Start(1);
                float distance = 0f;
                while (maneuver.Active)
                {
                    maneuver.Step(dt, 1f, out float slide, out _, out _);
                    distance += slide;
                }
                return distance;
            }
            Assert.AreEqual(Travel(10f), Travel(155f), .001f);
        }

        [Test]
        public void SmallerLayerSignalsExitOnce()
        {
            var g = new MiningGame(4, 154, 100, 100, miningTime: 10) { Steady = true };
            int exits = 0;
            g.InsideChanged += inside => { if (!inside) exits++; };
            g.Update(10f);
            g.SetInput(Vector2.right);
            g.Update(590f);
            Assert.AreEqual(1, g.Layer);
            Assert.IsFalse(g.Inside);
            g.Update(1f);
            Assert.AreEqual(1, exits);
        }

        [Test]
        public void FastMiningPaysOnlyActiveTime()
        {
            var g = new MiningGame(4, 154, 100, 100, miningTime: 10) { Steady = true };
            for (int i = 0; i < 24; i++) g.Update(100f);
            Assert.IsTrue(g.Won);
            float expected = 0f;
            for (int i = 0; i < 4; i++) expected += MiningGame.OreRate(i, 1f) * 6f;
            Assert.AreEqual(expected, g.Ore, .01f);
        }

        [TestCase(33.3333f)]
        [TestCase(16.6667f)]
        public void FractionalFramesExcludeExpiry(float dt)
        {
            var s = new NpcDeviceState(new NpcDeviceSpec { kind = NpcDeviceSpec.Kind.Cloud, durationMs = 4800f, bombEveryMs = 1200f });
            var v = new NpcDeviceState.View { playerNear = true };
            Assert.IsTrue(s.Step(1f, v, 0f, out _));
            int count = s.DueBombs;
            while (s.Active) { s.Step(dt, v, 0f, out _); count += s.DueBombs; }
            Assert.AreEqual(4, count);
        }

        [Test]
        public void LastIntervalCountsBeforeExpiry()
        {
            var s = new NpcDeviceState(new NpcDeviceSpec { kind = NpcDeviceSpec.Kind.BombSpreader });
            var v = new NpcDeviceState.View { playerNear = true };
            s.Step(1f, v, 0f, out _);
            s.Step(4500f, v, 0f, out _);
            Assert.AreEqual(3, s.DueBombs);
            s.Step(500f, v, 0f, out _);
            Assert.AreEqual(1, s.DueBombs);
        }

        [Test]
        public void PendingFlashSurvivesCooldown()
        {
            var s = new NpcDeviceState(new NpcDeviceSpec { kind = NpcDeviceSpec.Kind.FlashGrenade, delayMs = 25000f });
            var v = new NpcDeviceState.View { playerNear = true };
            s.Step(1f, v, 0f, out _);
            s.Step(5000f, v, 0f, out _);
            Assert.IsFalse(s.Step(15000f, v, 0f, out _));
            s.Step(5000f, v, 0f, out bool flashed);
            Assert.IsTrue(flashed);
        }

        [Test]
        public void ScriptsRemoveBlockersAndStopOnFailure()
        {
            var moves = new List<string> { "x" };
            var old = new List<string> { "x/a.dat" };
            var linux = PatchInstall.LinuxScript(1, "game", moves, old, new List<string>());
            StringAssert.Contains("rm -f \"../x/a.dat\" || failed=1", linux);
            StringAssert.Contains("rmdir \"../x\"", linux);
            Assert.Less(linux.IndexOf("rmdir \"../x\"", StringComparison.Ordinal), linux.IndexOf("move \"files/x\"", StringComparison.Ordinal));
            StringAssert.Contains("[ $failed = 0 ] || exit 1", linux);
            var windows = PatchInstall.WindowsScript(1, "game.exe", moves, old);
            StringAssert.Contains("if not %failed%==0 exit /b 1", windows);
            StringAssert.Contains("if exist \"..\\x\\a.dat\" set failed=1", windows);
            var mac = PatchInstall.MacScript(1, "/game.app", moves, old, new List<string>());
            StringAssert.Contains("2>codesign.log || failed=1\n[ $failed = 0 ] || exit 1", mac);
            Assert.Less(mac.IndexOf("2>codesign.log", StringComparison.Ordinal), mac.IndexOf("open \"$APP\"", StringComparison.Ordinal));
        }

        [Test]
        public void CleanupRetainsFailedOrIncompleteApply()
        {
            string dir = Path.Combine(Sandbox, "_update");
            Directory.CreateDirectory(Path.Combine(dir, "files"));
            File.WriteAllText(Path.Combine(dir, "state.json"), "{\"version\":\"1\"}");
            string file = Path.Combine(dir, "files", "pending");
            File.WriteAllText(file, "content");
            Assert.IsFalse(PatchInstall.CleanUpAppliedIn(dir, "1"));
            File.Delete(file);
            File.WriteAllText(Path.Combine(dir, "failed"), "");
            Assert.IsFalse(PatchInstall.CleanUpAppliedIn(dir, "1"));
        }

        string History => Path.Combine(Sandbox, "history");

        PatchPublish.Result Publish(string version, string name = "Guide.txt", string text = "same", string origin = "https://example.invalid/a/", string tag = null)
        {
            string file = Path.Combine(Sandbox, "input");
            File.WriteAllText(file, text);
            var build = new PatchPublish.Build
            {
                Platform = "Windows", Version = version, Dir = Sandbox,
                Files = new List<(string rel, string full)> { (name, file) },
            };
            return PatchPublish.Run(build, History, Path.Combine(Sandbox, "output"), tag: tag, packBase: origin);
        }

        [Test]
        public void RebuildUsesPublicationTagAndRetainsCleanupHistory()
        {
            const string tag = "2026.11.05";
            var first = Publish("2026.11.04.0900", "old.txt", tag: tag);
            Assert.IsTrue(PatchPublish.AddToHistory(History, File.ReadAllText(first.ManifestPath)));
            var replacement = Publish("2026.11.04.1300", "new.txt", "changed", tag: tag);
            Assert.IsTrue(PatchPublish.AddToHistory(History, File.ReadAllText(replacement.ManifestPath)));
            var later = Publish("2026.11.06.0900");
            Assert.AreEqual(1, later.NewChunks);
            CollectionAssert.AreEquivalent(new[] { "old.txt", "new.txt" }, later.Manifest.removed);
        }

        [Test]
        public void FailedTargetCannotDowngradeRunningBuild()
        {
            File.WriteAllText(Path.Combine(Sandbox, "failed"), "");
            File.WriteAllText(Path.Combine(Sandbox, "state.json"), "{\"version\":\"2026.11.04.1300\"}");
            Assert.IsNull(PatchInstall.FailedTarget(Sandbox, "2026.11.04.1500"));
            Assert.AreEqual("2026.11.04.1300", PatchInstall.FailedTarget(Sandbox, "2026.11.04.0900"));
        }

        [Test]
        public void RetryRemovesNestedDirectoriesWithoutDeletingMissingFiles()
        {
            var moves = new List<string> { "node" };
            var empty = new List<string>();
            var old = new[] { "node/sub/old.bin" };
            string linux = PatchInstall.LinuxScript(1, "game", moves, empty, new List<string> { "game" }, old);
            StringAssert.Contains("rmdir \"../node/sub\"", linux);
            StringAssert.Contains("[ -x \"../game\" ] || chmod", linux);
            StringAssert.DoesNotContain("old.bin", linux);
            StringAssert.Contains("node\\sub", PatchInstall.WindowsScript(1, "game", moves, empty, old));
            StringAssert.Contains("node/sub", PatchInstall.MacScript(1, "game", moves, empty, empty, old));
        }

        [Test]
        public void InvalidChunkRangesAreRejected()
        {
            var m = Publish("2026.11.01.0100").Manifest;
            Assert.IsNull(m.Problem(null));
            var c = m.chunks[0];
            c.packed = PatchInstall.MaxRange + 1;
            Assert.IsNotNull(m.Problem(null));
            c.packed = 0;
            c.offset = long.MaxValue;
            Assert.IsNotNull(m.Problem(null));
        }

        [Test]
        public void RejectedRepublishKeepsPreviousPack()
        {
            var first = Publish("2026.11.01.0100");
            byte[] pack = File.ReadAllBytes(first.PackPath);
            string manifest = File.ReadAllText(first.ManifestPath);
            Assert.Throws<InvalidOperationException>(() => Publish("2026.11.01.0200", "a&b.txt", "changed"));
            CollectionAssert.AreEqual(pack, File.ReadAllBytes(first.PackPath));
            Assert.AreEqual(manifest, File.ReadAllText(first.ManifestPath));
        }

        [Test]
        public void CaseOnlyWindowsRenameIsNotRemoved()
        {
            var first = Publish("2026.11.01.0100");
            Assert.IsTrue(PatchPublish.AddToHistory(History, File.ReadAllText(first.ManifestPath)));
            var next = Publish("2026.11.02.0100", "guide.txt");
            Assert.IsEmpty(next.Manifest.removed);
            Assert.AreEqual(0, next.NewChunks);
        }

        [Test]
        public void LocalAndOtherOriginPacksAreNotReused()
        {
            var first = Publish("2026.11.01.0100");
            Assert.AreEqual(1, Publish("2026.11.02.0100").NewChunks);
            Assert.IsTrue(PatchPublish.AddToHistory(History, File.ReadAllText(first.ManifestPath)));
            Assert.AreEqual(1, Publish("2026.11.03.0100", origin: "https://example.invalid/b/").NewChunks);
        }

        [Test]
        public void UnsafeHistoryComponentsAreRejected()
        {
            var m = Publish("2026.11.01.0100").Manifest;
            m.platform = "../outside";
            Assert.IsFalse(PatchPublish.AddToHistory(History, JsonUtility.ToJson(m)));
            Assert.IsEmpty(Directory.GetFiles(History));
        }

        [Test]
        public void RiftDrainsOnlyAfterDelay()
        {
            var run = new RiftRun();
            run.BeginStage(0f, 0f);
            run.Tick(9.5f);
            run.Tick(1f);
            Assert.AreEqual(1f - .5f * RiftRun.ResolveDrainPerS, run.Resolve, .00001f);
        }

        [Test]
        public void RestoringFullEnergyClearsStarvation()
        {
            var v = new VoidEnergy { HasFuel = () => false };
            v.TryPay(1);
            v.Step(.1f);
            Assert.IsTrue(v.Starved);
            v.Refill();
            Assert.IsFalse(v.Starved);
            v.TryPay(1);
            v.Step(.1f);
            v.AddRegular(1);
            Assert.IsFalse(v.Starved);
        }
    }
}
