using System.Collections;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class SpaceDustLifetimeTests : PlayModeTest
    {
        [UnityTest]
        public IEnumerator RebuildAndDestructionReleaseOnlyTheFieldsOwnGpuObjects()
        {
            var shader = Shader.Find("GoF2/SpaceDust");
            Assert.IsNotNull(shader);
            var template = new Material(shader);
            var go = new GameObject("dust lifetime check");
            try
            {
                var dust = go.AddComponent<SpaceDust>();
                void Build() => dust.Build(template, 2, 20f, 60f, Color.white, 10000f, 5000f, 2000f);
                Build();
                var firstMesh = go.GetComponent<MeshFilter>().sharedMesh;
                var firstMaterial = go.GetComponent<MeshRenderer>().sharedMaterial;
                Assert.IsTrue(firstMesh != null);
                Assert.IsTrue(firstMaterial != null);
                Assert.AreNotSame(template, firstMaterial);
                Build();
                yield return null;
                yield return null;
                Assert.IsTrue(firstMesh == null, "rebuilding releases the old generated mesh without an asset sweep");
                Assert.IsTrue(firstMaterial == null, "rebuilding releases the old private material");
                var nextMesh = go.GetComponent<MeshFilter>().sharedMesh;
                var nextMaterial = go.GetComponent<MeshRenderer>().sharedMaterial;
                Assert.IsTrue(nextMesh != null);
                Assert.IsTrue(nextMaterial != null);
                Object.Destroy(go);
                yield return null;
                yield return null;
                Assert.IsTrue(nextMesh == null, "destroying the field releases its generated mesh");
                Assert.IsTrue(nextMaterial == null, "destroying the field releases its private material");
                Assert.IsTrue(template != null, "the shared source material is never owned by the field");
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                Object.DestroyImmediate(template);
            }
        }
    }
}
