using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class BlazeOcclusionTests
    {
        static string ShaderSource(string path) => File.ReadAllText(Path.Combine(Application.dataPath, path));

        [Test]
        public void BlazePassesUseDepthTestingAndHullFamiliesHaveALateDepthSource()
        {
            string haze = ShaderSource("Resources/GoF2Combat/BlazeHaze.shader");
            string additive = ShaderSource("Resources/GoF2Combat/BlazeAdditive.shader");
            StringAssert.Contains("ZTest LEqual", haze);
            StringAssert.Contains("ZTest LEqual", additive);
            StringAssert.DoesNotContain("ZTest Always", haze);
            StringAssert.DoesNotContain("ZTest Always", additive);

            Assert.That(Shader.Find("GoF2/Hull"), Is.Not.Null, "stock and mod hulls need URP's DepthOnly pass");
            Assert.That(Shader.Find("GoF2/ModUnlit"), Is.Not.Null, "mod unlit hulls need the late blaze depth pass");
            Assert.GreaterOrEqual(Shader.Find("GoF2/Hull").FindPass("DepthOnly"), 0);
            Assert.GreaterOrEqual(Shader.Find("GoF2/ModUnlit").FindPass("GoF2BlazeDepth"), 0);
            StringAssert.Contains("BlazeDepthTag", ShaderSource("Scripts/Runtime/Space/CloakPass.cs"));
            StringAssert.Contains("DepthOnlyTag", ShaderSource("Scripts/Runtime/Space/CloakPass.cs"));
        }
    }
}
