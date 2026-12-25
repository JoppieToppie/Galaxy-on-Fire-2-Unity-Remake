using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using GoF2Remake.Visuals;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes21Tests : NpcTestBase
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
        readonly List<GameObject> made = new();

        GameObject Make()
        {
            var go = new GameObject();
            made.Add(go);
            return go;
        }

        [TearDown]
        public void Cleanup()
        {
            foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
            made.Clear();
        }

        [Test]
        public void RestoreDuringGrowth()
        {
            var scale = new ArrivalScale();
            var t = Make().transform;
            scale.Add(t, true);
            scale.Restore();
            Assert.AreEqual(Vector3.one, t.localScale);
        }

        [Test]
        public void MirrorSecondMaterial()
        {
            var src = Make().AddComponent<MeshRenderer>();
            var dst = Make().AddComponent<MeshRenderer>();
            src.sharedMaterials = new Material[2];
            var block = new MaterialPropertyBlock();
            block.SetFloat("_FlameLevel", 0.3f);
            src.SetPropertyBlock(block, 1);
            typeof(AutoLods).GetMethod("Mirror", Static).Invoke(null, new object[] { src, dst });
            block.Clear();
            dst.GetPropertyBlock(block, 1);
            Assert.AreEqual(0.3f, block.GetFloat("_FlameLevel"));
        }

        [Test]
        public void KeepNamedPart()
        {
            var root = Make();
            var part = Make();
            part.name = "part_lod_gen_x";
            part.transform.SetParent(root.transform);
            typeof(AutoLods).GetMethod("Setup", Instance).Invoke(root.AddComponent<AutoLods>(), null);
            Assert.IsTrue(part != null);
        }

        [Test]
        public void BloomKeepsFade()
        {
            var sky = Make().AddComponent<Backdrop>();
            var r = Make().AddComponent<MeshRenderer>();
            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", new Color(1f, 1f, 1f, 0.25f));
            r.SetPropertyBlock(block);
            var sun = typeof(Backdrop).GetField("sun", Instance);
            var body = System.Activator.CreateInstance(sun.FieldType, true);
            sun.FieldType.GetField("r").SetValue(body, r);
            sun.SetValue(sky, body);
            typeof(Backdrop).GetMethod("ApplySunGlow", Instance).Invoke(sky, null);
            r.GetPropertyBlock(block);
            Assert.AreEqual(0.25f, block.GetColor("_Color").a);
        }

        [Test]
        public void OnlyOneDeathGrantsGear()
        {
            Session.CapitalLootReadyAt = 0f;
            var grant = typeof(CapitalShips).GetMethod("GrantGear", Static);
            var first = new List<ItemStack>();
            var second = new List<ItemStack>();
            grant.Invoke(null, new object[] { Db, first });
            grant.Invoke(null, new object[] { Db, second });
            Assert.IsNotEmpty(first);
            Assert.IsEmpty(second);
        }

        [Test]
        public void CustomStockBeforeAmmoAndCells()
        {
            var dock = new NpcShipType.Docking { gear = 0 };
            dock.sells.Add(new NpcShipType.LootEntry { item = 36 });
            dock.sells.Add(new NpcShipType.LootEntry { item = GalaxyMap.EnergyCellItem });
            var store = new CapitalShips.Store(0, dock);
            var offers = CapitalShips.ResupplyOffers(Db, null, store);
            Assert.AreEqual(1, offers.Single(o => o.item == 36 && o.kind == CapitalShips.OfferKind.Ammo).stock);
            Assert.AreEqual(1, store.Left(Db, 36));
            Assert.AreEqual(1, offers.Count(o => o.item == GalaxyMap.EnergyCellItem));
        }

        [Test]
        public void BlackFlashIsDark()
        {
            var flash = FxFlash.Spawn(new CustomFxEmitter { light = 100, lightIntensity = 2, color = new float[3] }, Make().transform, 1f);
            Assert.AreEqual(0f, flash.At(0f).intensity);
        }

        [Test]
        public void DelayedFlashCancelled()
        {
            var e = new CustomFxEmitter { light = 100, loop = true, bursts = new[] { 0.5f, 1f }, duration = 1 };
            var flash = FxFlash.Spawn(e, Make().transform, 1f);
            flash.Step(0.1f);
            flash.StopLooping();
            flash.Step(0.5f);
            Assert.IsFalse(flash.Light.enabled);
        }

        [Test]
        public void RouteIncludesMarker()
        {
            var point = new Vector3(200, 50, -400);
            var lane = new StationTables.HangarLane { outward = Vector3.forward, gateSpan = new Vector2(0, 100), cruise = 50, via = new[] { point } };
            var flight = HangarFlight.Arrival(Make().transform, lane, new Vector3(200, 0, -700), Quaternion.identity, null, 0f);
            Assert.Less(flight.Path.Min(p => Vector3.Distance(p, point)), 0.5f);
        }

        [Test]
        public void ImpossibleRouteIsNotDirect()
        {
            Assert.IsNull(HangarFlight.PillarRoute(Vector2.zero, Vector2.right * 500, new[] { new Vector3(250, 0, 10000) }, 10f));
        }

        HangarTraffic TrafficForTest() => new HangarTraffic(new StationTables.HangarLane(), 2, 2,
            new List<HangarTraffic.Parked>(), null, () => 0, (slot, ship, rot) => Vector3.zero, (ship, pos, rot) => Make(), false, true);

        [Test]
        public void NpcIsNotGuestZero()
        {
            var traffic = TrafficForTest();
            traffic.RemoteNpcLands(3, 0, 0f);
            Assert.IsFalse(traffic.HasGuest(0));
            traffic.GuestLeaves(0, true);
            var orders = (System.Collections.ICollection)typeof(HangarTraffic).GetField("orders", Instance).GetValue(traffic);
            Assert.AreEqual(1, orders.Count);
        }

        [Test]
        public void RedockingCancelsDeparture()
        {
            var traffic = TrafficForTest();
            traffic.GuestArrives(7, 0, false);
            traffic.GuestLeaves(7, true);
            traffic.GuestArrives(7, 0, false);
            traffic.Update(16f, false);
            Assert.IsNotNull(traffic.GuestShip(7));
            Assert.IsFalse(traffic.Busy);
        }

        [Test]
        public void LaunchOutsideOffsetHull()
        {
            var station = Make().AddComponent<MobileStation>();
            var bounds = new Bounds(Vector3.right * 500, Vector3.one * 1000);
            typeof(MobileStation).GetProperty("LocalBounds").SetValue(station, bounds);
            Assert.Greater(station.LaunchPose().position.x, bounds.max.x);
        }

        [Test]
        public void EndOnAxisIsNotPickable()
        {
            var root = Make();
            root.SetActive(false);
            var gizmo = root.AddComponent<ModBuilderGizmo>();
            gizmo.cam = Make().AddComponent<Camera>();
            gizmo.cam.pixelRect = new Rect(0, 0, 1600, 1200);
            gizmo.cam.transform.SetPositionAndRotation(Vector3.up * 10, Quaternion.Euler(90, 0, 0));
            typeof(ModBuilderGizmo).GetProperty("Ship").SetValue(gizmo, root.transform);
            var mounts = new List<WeaponMount> { new WeaponMount { position_engine = new int[3] } };
            typeof(ModBuilderGizmo).GetProperty("Mounts").SetValue(gizmo, mounts);
            gizmo.Selected = 0;
            Assert.AreEqual(-1, gizmo.PickAxis(gizmo.cam.WorldToScreenPoint(Vector3.zero)));
        }

        [Test]
        public void EmptyEmitterDoesNotStart()
        {
            var fx = new CustomFx { emitters = new[] { new CustomFxEmitter { rate = 0 } } };
            var root = ModDeathFx.Play(null, fx, Vector3.zero, Quaternion.identity, Vector3.zero, 1f, out int started);
            made.Add(root);
            Assert.AreEqual(0, started);
            Assert.AreEqual(0, root.transform.childCount);
        }

        [Test]
        public void BurstDoesNotWrap()
        {
            var e = new CustomFxEmitter { bursts = new[] { 0f, 40000f } };
            var ps = ModDeathFx.Build(null, e, Make().transform, Vector3.zero, 1f, out _);
            Assert.AreEqual(2000f, ps.emission.GetBurst(0).count.constant);
        }

        [Test]
        public void DriftIncludesTrailTail()
        {
            var e = new CustomFxEmitter { loop = true, rate = 1, life = new[] { 2f },
                trail = new CustomFxTrail { image = "trail", every = 1, life = new[] { 2f } } };
            var part = new CustomDriftPart { fx = new CustomFx { emitters = new[] { e } } };
            var drift = ModDriftFx.Start(null, new CustomDriftFx { parts = new[] { part } }, Make().transform);
            Assert.GreaterOrEqual((float)typeof(ModDriftFx).GetField("longestS", Instance).GetValue(drift), 4f);
        }

        [Test]
        public void FadeDoesNotIncreaseCloak()
        {
            var cloak = new NpcCloak(null);
            cloak.Cloak(5000f);
            cloak.Update(200f, false, false);
            cloak.FadeOut();
            Assert.LessOrEqual(cloak.Percentage, 10.5f);
            Assert.IsFalse(cloak.Hidden);
        }

        [Test]
        public void DpsUsesGunInterval()
        {
            var go = Make();
            go.SetActive(false);
            var ship = go.AddComponent<NpcShip>();
            var gun = new Gun(new ItemData { index = 0, categoryId = 0 }, 100f, 2000f, 1, 5000f, 20f);
            typeof(NpcShip).GetField("gun", Instance).SetValue(ship, gun);
            Assert.AreEqual(50f, ship.GunDps);
        }
    }
}
