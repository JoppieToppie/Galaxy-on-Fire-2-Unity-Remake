using System.Collections;
using GoF2Remake.Data;
using GoF2Remake.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class StarMapDepthTests : PlayModeTest
    {
        // Keep fixture controls local: the upstream map does not expose the fork's player-check API.
        static bool WorldReady(StarMap map) => map != null && Get<GameObject>(map, "world") != null && Get<Camera>(map, "cam") != null;

        static void SetField(StarMap map, string field, object value)
        {
            var info = typeof(StarMap).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(info, field);
            info.SetValue(map, value);
        }

        static void CloseMap(StarMap map) => Invoke(map, "Close", new StarMapResult { station = -1 });

        static bool ShowOverview(StarMap map)
        {
            if (!WorldReady(map)) return false;
            Invoke(map, "SetOverview", true);
            SetField(map, "overviewT", 1f); // observe the completed view without spending a zoom animation per fixture
            Invoke(map, "UpdateCamera");
            return true;
        }

        static bool ShowSystem(StarMap map, int system)
        {
            if (!WorldReady(map) || system < 0 || system >= Get<Transform[]>(map, "suns").Length) return false;
            Invoke(map, "DestroySystem");
            foreach (var field in new[] { "selected", "centred", "zoomSystem" }) SetField(map, field, system);
            Invoke(map, "BuildSystem", system);
            Invoke(map, "FillSystemHeader", system);
            SetField(map, "systemView", true);
            SetField(map, "zoomDir", 0);
            SetField(map, "fade", 0f);
            Invoke(map, "UpdateCamera");
            Invoke(map, "UpdateSystemTransforms");
            return true;
        }

        [UnityTest]
        public IEnumerator StationMapStaysOpenAcrossTheFirstVoidInvasion([Values(31, 32, 43)] int step)
        {
            FreePlayAt(Db.Stations.Find(s => s.system == 19).index);
            Session.FreePlay = false;
            Session.CampaignMission = step;
            Session.VoidInvasionSystem = step == 32 ? 18 : -10;
            Session.VoidInvasionStation = step == 32 ? 91 : -10;
            using var hints = new SettingsScope<bool>(() => Settings.TutorialHints, v => Settings.TutorialHints = v);
            Settings.TutorialHints = false;
            yield return Load("Station");
            var menu = Find<StationMenu>();
            yield return WaitFor(() => !Get<bool>(menu, "UiBlocked") && !Get<bool>(menu, "ArrivalPending"), 15f, "the station map button");
            for (int opening = 0; opening < 2; opening++)
            {
                Invoke(menu, "OpenMap");
                var map = Find<StarMap>();
                Assert.IsNotNull(map, "the actual station action opens the map at step " + step);
                try
                {
                    yield return WaitFor(() => WorldReady(map), 15f, "the story map");
                    Assert.AreEqual(step == 32, Get<Transform>(map, "wormhole") != null, "the active invasion has its real marker");
                    for (int frame = 0; frame < 12; frame++)
                    {
                        System.Threading.Thread.Sleep(40); // bounded slow-frame sample of the reported mobile transition
                        yield return null;
                        Assert.IsTrue(StarMap.IsOpen && Get<Camera>(map, "cam").enabled, "map remains open and renders");
                    }
                }
                finally { if (map != null) CloseMap(map); }
                yield return null;
                yield return null;
                Assert.IsFalse(StarMap.IsOpen);
            }
        }

        [UnityTest]
        public IEnumerator ContainedSupernovaMaterialIsReleasedWithMap()
        {
            FreePlayAt(78);
            yield return Load("Station");
            Session.UseCompletedWorld();
            Session.SystemShown[27] = true;
            StarMap map = null;
            Material material = null;
            try
            {
                map = StarMap.Open(Database.Load(), StarMapMode.Mission, true, _ => { });
                yield return WaitFor(() => WorldReady(map), 15f, "the completed-world map");
                material = Get<Material>(map, "containedSun");
                Assert.IsNotNull(material, "the calm supernova sun has its own material");
                CloseMap(map);
                yield return null;
                yield return null;
                yield return null;
                Assert.IsTrue(material == null, "closing the map must release its private contained-sun material");
            }
            finally
            {
                if (map != null) CloseMap(map);
                if (material != null) Object.Destroy(material); // leave no leak after the original-code reproduction
            }
        }

        [UnityTest]
        public IEnumerator ModSystemsRemainVisibleAndCentreWithoutOvershooting([Values(112, 120, -1200)] int depth)
        {
            FreePlayAt(78);
            yield return Load("Station");
            var db = Database.Load(); // builder-style mutable copy, never Database.Shared
            db.Systems.Find(s => s.index == 0).mapPosition = new MapPos { x = -35, y = 135, z = depth };
            Session.SystemShown[0] = true; // system 0 is hidden in this fresh save; the builder case must expose it
            var map = StarMap.Open(db, StarMapMode.Mission, true, _ => { });
            try
            {
                yield return WaitFor(() => WorldReady(map), 15f, "the map");
                var camera = Get<Camera>(map, "cam");
                var sun = Get<Transform[]>(map, "suns")[0];
                Assert.IsNotNull(sun);
                map.FocusSystem(0);
                var point = camera.WorldToViewportPoint(sun.position);
                Assert.Greater(point.z, camera.nearClipPlane, "selected sun is ahead of the near plane");
                Assert.Less(point.z, camera.farClipPlane, "selected sun is inside the far plane");
                Vector2 Error() => new Vector2(sun.position.x - camera.transform.position.x, sun.position.y - camera.transform.position.y);
                var previous = Error();
                for (int i = 0; i < 12 && Get<bool>(map, "autoCentre"); i++)
                {
                    System.Threading.Thread.Sleep(40); // a bounded slow-frame sample: the old pixel-to-pan gain overshot
                    yield return null;
                    var next = Error();
                    Assert.GreaterOrEqual(Vector2.Dot(previous, next), -0.01f, "centring must approach without reversing past the target");
                    Assert.LessOrEqual(next.sqrMagnitude, previous.sqrMagnitude + 0.05f, "centring must converge at slow frame rates");
                    previous = next;
                }
                yield return WaitFor(() => !Get<bool>(map, "autoCentre"), 8f, "centred mod system");
                Assert.AreEqual(0, Get<int>(map, "centred"));
                yield return Run(0.5f); // the pan spring must not pull the system away afterwards
                point = camera.WorldToViewportPoint(sun.position);
                Assert.AreEqual(0.5f, point.x, 0.12f);
                Assert.AreEqual(0.5f, point.y, 0.15f);
                Assert.IsTrue(ShowOverview(map));
                foreach (var visible in Get<Transform[]>(map, "suns"))
                {
                    if (visible == null) continue;
                    var p = camera.WorldToViewportPoint(visible.position);
                    Assert.Greater(p.z, camera.nearClipPlane, "overview keeps every visible sun in front");
                    Assert.Less(p.z, camera.farClipPlane, "overview keeps every visible sun within the far plane");
                    Assert.That(p.x, Is.InRange(0f, 1f), "overview horizontal frame");
                    Assert.That(p.y, Is.InRange(0f, 1f), "overview vertical frame");
                }
                Assert.IsTrue(ShowSystem(map, 0));
                point = camera.WorldToViewportPoint(sun.position);
                Assert.Greater(point.z, camera.nearClipPlane, "zoomed mod system");
                Assert.Less(point.z, camera.farClipPlane, "zoomed mod system");
            }
            finally { if (map != null) CloseMap(map); }
        }
    }
}
