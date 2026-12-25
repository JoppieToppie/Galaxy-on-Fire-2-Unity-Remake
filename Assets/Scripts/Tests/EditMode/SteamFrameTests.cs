using NUnit.Framework;
using GoF2Remake.Vr;
using System.IO;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public sealed class SteamFrameTests
    {
        [Test]
        public void FramePolicyUsesSafeMobileValues()
        {
            Assert.That(SteamFrameRuntime.MinimumAndroidApi, Is.GreaterThanOrEqualTo(29));
            Assert.That(SteamFrameRuntime.MobileMsaa, Is.EqualTo(4));
            Assert.That(SteamFrameRuntime.RenderScale, Is.InRange(0.5f, 1f));
            Assert.That(SteamFrameRuntime.LodBias, Is.LessThan(1f));
        }

        [Test]
        public void FrameControllerMappingCoversFlightAndMenus()
        {
            Assert.That(SteamFrameRuntime.ControllerBindings, Has.Length.EqualTo(7));
            StringAssert.Contains("thumbstick", SteamFrameRuntime.ControllerBindings[0].frameControl);
            StringAssert.Contains("trigger", SteamFrameRuntime.ControllerBindings[1].frameControl);
            StringAssert.Contains("faceButton", SteamFrameRuntime.ControllerBindings[3].frameControl);
            StringAssert.Contains("menu", SteamFrameRuntime.ControllerBindings[5].frameControl);
        }

        [Test]
        public void HighestRefreshRateIsTheHighestRateWithinMeasuredBudget()
        {
            var rates = new[] { 72f, 90f, 120f };
            Assert.That(SteamFrameRuntime.SelectHighestHeldRate(rates, 10.5f), Is.EqualTo(1));
            Assert.That(SteamFrameRuntime.SelectHighestHeldRate(rates, 7.5f), Is.EqualTo(2));
        }

        [Test]
        public void PhoneProfileHasNoFrameDefineAndKeepsItsOwnId()
        {
            string root = Path.Combine(Application.dataPath, "Settings/Build Profiles");
            string phone = File.ReadAllText(Path.Combine(root, "Android Vulkan.asset"));
            string frame = File.ReadAllText(Path.Combine(root, "Android VR (Steam Frame).asset"));
            StringAssert.DoesNotContain("GOF2_STEAM_FRAME_VR", phone);
            StringAssert.Contains("GOF2_STEAM_FRAME_VR", frame);
            StringAssert.Contains("com.joppietoppie.gof2remake", phone);
            StringAssert.Contains("com.joppietoppie.gof2remake.vr", frame);
        }

        [Test]
        public void NonFrameDefaultsUseGenericControllerLabel()
        {
            Assert.That(SteamFrameRuntime.ControllerLabel, Is.EqualTo("Controller"));
        }
    }
}
