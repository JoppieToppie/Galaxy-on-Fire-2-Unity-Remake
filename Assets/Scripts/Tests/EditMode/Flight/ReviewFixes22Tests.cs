using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class ReviewFixes22Tests
    {
        const BindingFlags StaticField = BindingFlags.Static | BindingFlags.NonPublic;

        [Test]
        public void StormKeepsSchedulingRemainders()
        {
            var state = Random.state;
            try
            {
                Random.InitState(22);
                int total = 0;
                for (int run = 0; run < 10; run++)
                {
                    float next = OrbitStorm.NextFlashMs(10f);
                    for (int i = 0; i < 3030; i++) total += OrbitStorm.Flashes(ref next, 33f, 10f);
                }
                Assert.That(total, Is.InRange(9500, 10500));
            }
            finally { Random.state = state; }
        }

        [Test]
        public void PouchStopsAtFirstProximityEvenWhenLaterShipRegisteredFirst()
        {
            var pouch = new GameObject("pouch");
            var far = new GameObject("far");
            var near = new GameObject("near");
            try
            {
                far.transform.position = new Vector3(100, 27, 0);
                near.transform.position = new Vector3(0, 27, 0);
                far.AddComponent<Target>().isShip = true;
                near.AddComponent<Target>().isShip = true;
                Target.All.Add(far.GetComponent<Target>());   // OnEnable does not run in EditMode
                Target.All.Add(near.GetComponent<Target>());
                var item = pouch.AddComponent<Portable>();
                var hit = typeof(Portable).GetMethod("NearShip", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.IsTrue((bool)hit.Invoke(item, new object[] { Vector3.right * 108f }));
                Assert.AreEqual(Vector3.zero, pouch.transform.position);
            }
            finally
            {
                Target.All.Remove(far.GetComponent<Target>());
                Target.All.Remove(near.GetComponent<Target>());
                Object.DestroyImmediate(pouch);
                Object.DestroyImmediate(far);
                Object.DestroyImmediate(near);
            }
        }

        [Test]
        public void BurstDetectsPassBetweenSamples()
        {
            Assert.IsTrue(Portable.SegmentNearShip(new Vector3(-18, 27, 0), new Vector3(18, 27, 0),
                Vector3.zero, 30f, out var closest));
            Assert.AreEqual(new Vector3(0, 27, 0), closest);
        }

        [Test]
        public void PlanetMissingBeforeRefreshRetriesMalformedData()
        {
            string key = System.Guid.NewGuid().ToString("N");
            string root = Path.Combine(Path.GetTempPath(), key);
            var oldRoot = typeof(GameContent).GetField("root", StaticField).GetValue(null) as string;
            var data = (Dictionary<string, Texture2D>)typeof(OriginalTextures).GetField("data", StaticField).GetValue(null);
            string rel = "Resources/" + RebuiltPlanets.Folder + "/" + key + "/";
            var maps = new[] { "albedo.png", "face.png", "corr.png" };
            try
            {
                string dir = Directory.CreateDirectory(Path.Combine(root, rel)).FullName;
                File.WriteAllText(Path.Combine(root, "_manifest.tsv"), OriginalConverter.ManifestHeader + "\n");
                GameContent.Root = root;
                Assert.IsFalse(RebuiltPlanets.Has(key));
                File.WriteAllText(Path.Combine(dir, "planet.json"), "{\"centre\":[]}");
                foreach (var map in maps) File.WriteAllBytes(Path.Combine(dir, map), PngWriter.Encode(new byte[4], 1, 1));
                Assert.IsFalse(RebuiltPlanets.Has(key));
                RebuiltPlanets.ClearCache();
                LogAssert.Expect(LogType.Warning, new Regex("RebuiltPlanets: " + key + "/planet.json:"));
                Assert.IsFalse(RebuiltPlanets.Has(key));
            }
            finally
            {
                foreach (var map in maps)
                    if (data.TryGetValue(rel + map, out var t)) { data.Remove(rel + map); Object.DestroyImmediate(t); }
                GameContent.Root = oldRoot;
                RebuiltPlanets.ClearCache();
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Test]
        public void RetiringSurvivorsRemovesShips()
        {
            var go = new GameObject();
            try
            {
                var ship = go.AddComponent<NpcShip>();
                var target = go.AddComponent<Target>();
                target.hitpoints = new Hitpoints(100);
                typeof(NpcShip).GetProperty("Target").SetValue(ship, target);
                var ships = new List<NpcShip> { null, ship };
                RiftEncounter.Retire(ships);
                Assert.IsEmpty(ships);
                Assert.IsFalse(go.activeSelf);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [TestCase(60)]
        [TestCase(144)]
        public void RepairsPreserveFractionalPoints(int fps)
        {
            double a = 0, b = 0;
            int regen = 0, repairs = 0;
            for (int i = 0; i < fps; i++)
            {
                regen += RiftEncounter.RegenStep(ref a, 200, 1f / fps);
                repairs += ShipInNeed.RepairStep(ref b, 1f / fps);
            }
            Assert.AreEqual(5, regen);
            Assert.AreEqual(75, repairs, 1);
        }

        [Test]
        public void RetiredGridReleasesBothTextures()
        {
            var retired = (List<(Texture2D, Texture2D)>)typeof(SkyStars).GetField("retired", StaticField).GetValue(null);
            var index = new Texture2D(1, 1);
            var data = new Texture2D(1, 1);
            try
            {
                retired.Add((index, data));
                SkyStars.ReleaseUnusedGrids();
                Assert.IsTrue(index == null && data == null);
            }
            finally
            {
                retired.Remove((index, data));
                if (index != null) Object.DestroyImmediate(index);
                if (data != null) Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void OverflowingStarCountIsEmpty()
        {
            var b = new byte[12];
            System.Text.Encoding.ASCII.GetBytes("GSL1").CopyTo(b, 0);
            System.BitConverter.GetBytes(76695845).CopyTo(b, 4);
            Assert.IsEmpty(SkyStars.Parse(b));
        }

        [Test]
        public void TravelFailureUsesArrivalSnapshot()
        {
            var pending = typeof(SystemJump).GetField("pendingFailureArrival", StaticField);
            var old = pending.GetValue(null);
            var travel = Session.ArrivedByTravel;
            var hull = Session.PlayerHull;
            var shield = Session.PlayerShield;
            var armor = Session.PlayerArmor;
            var go = new GameObject();
            go.SetActive(false);
            try
            {
                var jump = go.AddComponent<SystemJump>();
                var health = go.AddComponent<PlayerHealth>();
                var target = go.AddComponent<Target>();
                target.hitpoints = new Hitpoints(100);
                typeof(PlayerHealth).GetProperty("Target").SetValue(health, target);
                GameHooks.ModJumpResult? result = new GameHooks.ModJumpResult(3, 0, -1, 40, true);
                pending.SetValue(null, (3, result, (Modding.ModJumpFx.Spec)null));
                Session.ArrivedByTravel = false;
                jump.ApplyArrivalFailure(3, health, true);
                Assert.AreEqual(40, health.Hp.hull);
                Assert.IsNull(pending.GetValue(null));
            }
            finally
            {
                Object.DestroyImmediate(go);
                pending.SetValue(null, old);
                Session.ArrivedByTravel = travel;
                Session.PlayerHull = hull;
                Session.PlayerShield = shield;
                Session.PlayerArmor = armor;
            }
        }

        [Test]
        public void DelayedChatterAppearsAfterFiveSeconds()
        {
            var go = new GameObject();
            try
            {
                var traffic = go.AddComponent<Traffic>();
                traffic.Say(new Traffic.Chatter { text = "test", delayMs = 5000f });
                traffic.UpdateChatter(0);
                traffic.UpdateChatter(4000);
                Assert.IsNull(traffic.ChatterVisible);
                traffic.UpdateChatter(1000);
                Assert.AreEqual("test", traffic.ChatterVisible.text);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void WormholeKeepsSubMillisecondRemainder()
        {
            double timer = 0;
            for (int i = 0; i < 1200; i++) Wormhole.AdvanceTimer(ref timer, 1f / 120f);
            Assert.AreEqual(10000, timer, 1);
        }
    }
}
