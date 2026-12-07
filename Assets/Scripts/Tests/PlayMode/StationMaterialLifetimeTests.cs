using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class StationMaterialLifetimeTests : PlayModeTest
    {
        [UnityTest]
        public IEnumerator RebuildingTheHangarReleasesItsPrivateMaterials()
        {
            FreePlayAt(78);
            yield return Load("Station");
            var level = Find<StationLevel>();
            var owner = level.HangarRoom.GetComponent<StationRoomMaterials>();
            Assert.IsNotNull(owner);
            var copies = Get<List<Material>>(owner, "owned").ToArray();
            Assert.Greater(copies.Length, 0, "private depth / lighting materials");
            level.RebuildHangarAs(level.HangarIndex, level.Layout.raceId);
            yield return null;
            yield return null;
            Assert.IsTrue(copies.All(m => m == null), "old room's GPU materials released without UnloadUnusedAssets");
            var next = level.HangarRoom.GetComponent<StationRoomMaterials>();
            Assert.IsNotNull(next);
            copies = Get<List<Material>>(next, "owned").ToArray();
            yield return Load("MainMenu");
            Assert.IsTrue(copies.All(m => m == null), "final room unload releases its copies too");
        }
    }
}
