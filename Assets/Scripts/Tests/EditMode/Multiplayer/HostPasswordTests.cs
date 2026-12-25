using System;
using System.IO;
using System.Reflection;
using GoF2Remake.Multiplayer;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class HostPasswordTests
    {
        string folder, path, legacy;
        [SetUp] public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "gof2-password-fixture-" + Guid.NewGuid().ToString("N"));
            path = Path.Combine(folder, "identity", "password.txt");
            legacy = "gof2-test-password-" + Guid.NewGuid().ToString("N");
        }
        [TearDown] public void TearDown()
        {
            PlayerPrefs.DeleteKey(legacy);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        [Test] public void ExistingPasswordMigratesAndIsRememberedWithoutTheGeneralPreference()
        {
            PlayerPrefs.SetString(legacy, "remembered-fixture");
            Assert.IsTrue(NetHostPassword.TryLoad(path, legacy, out string first));
            Assert.AreEqual("remembered-fixture", first);
            Assert.IsFalse(PlayerPrefs.HasKey(legacy));
            Assert.IsTrue(NetHostPassword.TryLoad(path, legacy, out string again));
            Assert.AreEqual(first, again);
        }
        [Test] public void FailedMigrationKeepsTheOldSettingAndItsEffectivePassword()
        {
            Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "blocked"), "control");
            PlayerPrefs.SetString(legacy, "remembered-fixture");
            Assert.IsTrue(NetHostPassword.TryLoad(Path.Combine(folder, "blocked", "password"), legacy, out string value));
            Assert.AreEqual("remembered-fixture", value);
            Assert.IsTrue(PlayerPrefs.HasKey(legacy));
        }
        [Test] public void ACorruptStoredSettingDoesNotFallBackToAnEmptyOrOlderPassword()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, new byte[] { 0xc0, 0xaf });
            PlayerPrefs.SetString(legacy, "older-fixture");
            Assert.IsFalse(NetHostPassword.TryLoad(path, legacy, out _));
            Assert.IsTrue(PlayerPrefs.HasKey(legacy));
            CollectionAssert.AreEqual(new byte[] { 0xc0, 0xaf }, File.ReadAllBytes(path));
        }
        [Test] public void FailedAtomicReplacementLeavesTheDestinationAndNoTemporarySecret()
        {
            Directory.CreateDirectory(path); File.WriteAllText(Path.Combine(path, "control"), "keep");
            Assert.IsFalse(NetHostPassword.TrySave(path, "fixture"));
            Assert.AreEqual("keep", File.ReadAllText(Path.Combine(path, "control")));
            Assert.IsEmpty(Directory.GetFiles(Path.GetDirectoryName(path), "*.tmp"));
        }
        [Test] public void RememberedPasswordFileAndDirectoryArePrivateOnUnix()
        {
            Assert.IsTrue(NetHostPassword.TrySave(path, "fixture"));
            if (!OperatingSystem.IsWindows())
            {
                Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
                Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.GetDirectoryName(path)));
            }
        }
        [Test] public void MissingStoredAndLegacySettingsPreserveTheCallersCurrentChoice()
        {
            Assert.IsTrue(NetHostPassword.TryLoad(path, legacy, out string value));
            Assert.IsNull(value); Assert.IsFalse(File.Exists(path));
        }
        [Test] public void DeliberatelyClearingAPasswordSurvivesReload()
        {
            Assert.IsTrue(NetHostPassword.TrySave(path, "fixture"));
            Assert.IsTrue(NetHostPassword.TrySave(path, ""));
            Assert.IsTrue(NetHostPassword.TryLoad(path, legacy, out string value));
            Assert.AreEqual("", value);
        }
        [Test] public void AnUnreadableRememberedPasswordRefusesHostingBeforeOpeningSockets()
        {
            var flag = typeof(NetHostPassword).GetField("<Unavailable>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
            object previous = flag.GetValue(null); string status = NetGame.Status;
            var manager = Unity.Netcode.NetworkManager.Singleton;
            try
            {
                flag.SetValue(null, true); Assert.IsFalse(NetGame.StartHost());
                Assert.AreSame(manager, Unity.Netcode.NetworkManager.Singleton);
            }
            finally { flag.SetValue(null, previous); NetGame.Status = status; }
        }
    }
}
