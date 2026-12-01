// FxLightsTests.cs
// Feature: docs/notes/weapons.md "Shot and explosion lights": of a frame's offers only the FxLights.Max nearest the camera
// (none in edit mode: the origin) keep a light, nearest first.

using GoF2Remake.Flight;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class FxLightsTests
    {
        [Test]
        public void TheNearestOffersKeepTheLights()
        {
            FxLights.Add(Vector3.zero, Color.white, 10f, 1f);   // (the frame starts)
            FxLights.Clear();
            int[] order = { 7, 3, 11, 1, 9, 5, 12, 2, 10, 4, 8, 6 };
            foreach (int d in order) FxLights.Add(new Vector3(0f, 0f, d), Color.white, 10f, 1f);
            Assert.AreEqual(FxLights.Max, FxLights.Kept);
            for (int i = 0; i < FxLights.Max; i++) Assert.AreEqual(i + 1, FxLights.KeptAt(i).z, 1e-4f);
            FxLights.Add(Vector3.zero, Color.white, 10f, 0f);   // no intensity: no light
            Assert.AreEqual(1f, FxLights.KeptAt(0).z, 1e-4f);
        }
    }
}
