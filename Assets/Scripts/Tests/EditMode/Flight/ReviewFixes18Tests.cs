using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Visuals;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes18Tests : SandboxTest
    {
        readonly List<GameObject> objects = new List<GameObject>();
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        GameObject Make()
        {
            var go = new GameObject("Review18");
            objects.Add(go);
            return go;
        }

        static void Set(object o, string name, object value) => o.GetType().GetField(name, Private).SetValue(o, value);
        static object Call(object o, string name, params object[] args) => o.GetType().GetMethod(name, Private).Invoke(o, args);

        [TearDown]
        public void Cleanup()
        {
            foreach (var go in objects) if (go != null) Object.DestroyImmediate(go);
            objects.Clear();
        }

        Target Ship(float z)
        {
            var t = Make().AddComponent<Target>();
            t.transform.position = Vector3.forward * z;
            t.radius = 2f;
            t.isShip = t.hostileToPlayer = true;
            return t;
        }

        void Wall()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            objects.Add(go);
            go.transform.position = Vector3.forward * 50f;
            go.transform.localScale = new Vector3(20, 20, 2);
            Assert.IsNotNull(HullCollision.Attach(go, null, null, forceExact: true));
            Physics.SyncTransforms();
        }

        static Gun Shot(Gun.Kind kind = Gun.Kind.Laser) =>
            new Gun(new ItemData { index = 0, categoryId = (int)kind }, 10f, 1f, 2, 2000f, 20f);

        [Test]
        public void CrateKeepsSpawnPose()
        {
            var p = Vector3.right * 100f;
            var rotation = Quaternion.Euler(0, 45, 0);
            var go = Crate.Model(Crate.LookContainer, 0, null, p, rotation);
            objects.Add(go);
            Assert.AreEqual(p, go.transform.position);
            Assert.Less(Quaternion.Angle(rotation, go.transform.rotation), 0.1f);
        }

        [Test]
        public void SpinIsIndependentOfFrameRate() =>
            Assert.AreEqual(Crate.SpinDegrees(1000f / 30) * 30, Crate.SpinDegrees(1000f / 60) * 60, 0.001f);

        [Test]
        public void ReleaseTravelMatchesAtDifferentRates()
        {
            float Travel(float frames)
            {
                var speed = Vector2.right * 20;
                float sum = 0;
                for (int i = 0; i < 200; i++) sum += FreeLookCamera.Coast(ref speed, frames).x;
                return sum;
            }
            Assert.AreEqual(Travel(0.5f), Travel(0.25f), 0.002f);
        }

        [Test]
        public void CancellationCompletesOnce()
        {
            using var prefs = new DataUiTestKit.PrefsSnapshot();
            GameControls.ApplyStyle();
            var row = GameControls.Rows.First(r => r.HasSlot(BindSlot.Key1));
            int calls = 0;
            try
            {
                GameControls.Rebind(row, BindSlot.Key1, null, () => calls++);
                GameControls.CancelRebind();
                GameControls.CancelRebind();
                Assert.AreEqual(1, calls);
            }
            finally { GameControls.CancelRebind(); }
        }

        [Test]
        public void MovementEndsAtExpiry()
        {
            var gun = Shot();
            Assert.IsTrue(gun.Inject(Vector3.zero, Vector3.forward, Vector3.up, 10));
            gun.Hit += (_, _, _) => Assert.Fail("past expiry");
            gun.Update(50, new[] { Ship(30) }, null);
            Assert.AreEqual(10f, gun.bullets[0].position.z, 0.001f);
        }

        [Test]
        public void SceneryStopsHomingShortcut()
        {
            Wall();
            var gun = Shot(Gun.Kind.Missile);
            var target = Ship(60);
            bool stopped = false;
            gun.SceneryHit += _ => stopped = true;
            gun.Hit += (_, _, _) => Assert.Fail("through wall");
            Assert.IsTrue(gun.Inject(Vector3.zero, Vector3.forward, Vector3.up, 1000));
            gun.Update(70, new[] { target }, target);
            Assert.IsTrue(stopped);
        }

        [Test]
        public void UnarmedBombPassesItsGoal()
        {
            using var scope = new SettingsScope<bool>(() => Settings.BombArming, v => Settings.BombArming = v);
            Settings.BombArming = true;
            var gun = new Gun(new ItemData { categoryId = (int)Gun.Kind.Nuke, attrKeys = new[] { 105 }, attrValues = new[] { 1 } }, Vector3.zero, true);
            var t = Ship(20);
            gun.Hit += (_, _, _) => Assert.Fail("unarmed");
            Assert.IsTrue(gun.Inject(Vector3.zero, Vector3.forward, Vector3.up, 1000));
            gun.Update(30, new[] { t }, t);
            Assert.IsTrue(gun.BombInFlight);
        }

        [Test]
        public void MineChecksEveryContactBeforePulling()
        {
            var gun = new Gun(new ItemData { categoryId = (int)Gun.Kind.Mine, attrKeys = new[] { 14 }, attrValues = new[] { 200 } }, Vector3.zero, true);
            Assert.IsTrue(gun.Inject(Vector3.zero, Vector3.zero, Vector3.up, 1000));
            gun.Update(10, new[] { Ship(6), Ship(1) }, null);
            Assert.IsFalse(gun.IsActive(0));
        }

        [Test]
        public void PartialSalvoIsCentredWithIndependentSpread()
        {
            var gun = new Gun(new ItemData { categoryId = 1, attrKeys = new[] { 106 }, attrValues = new[] { 3 } }, Vector3.zero, false);
            for (int i = 1; i < gun.bullets.Length; i++) gun.bullets[i].timer = 500;
            gun.spreadError = 1;
            var saved = Random.state;
            try
            {
                Assert.AreEqual(0, gun.TryFire(Vector3.zero, Quaternion.identity, false));
                Assert.AreEqual(0f, gun.bullets[0].position.x, 0.0001f);
                Assert.Less(gun.bullets[0].velocity.x, 0f);
            }
            finally { Random.state = saved; }
        }

        [Test]
        public void UnarmedSceneryContactIsSilent()
        {
            using var scope = new SettingsScope<bool>(() => Settings.BombArming, v => Settings.BombArming = v);
            Settings.BombArming = true;
            Wall();
            var gun = Shot(Gun.Kind.Nuke);
            void Blast(Gun g, Vector3 at) { if (g == gun) Assert.Fail("unarmed blast"); }
            Gun.Detonated += Blast;
            try
            {
                Assert.IsTrue(gun.Inject(Vector3.zero, Vector3.forward, Vector3.up, 1000));
                gun.Update(60, new Target[0], null);
                Assert.IsFalse(gun.BombInFlight);
            }
            finally { Gun.Detonated -= Blast; }
        }

        [Test]
        public void SweptContactUsesEntryPoint()
        {
            using var scope = new SettingsScope<bool>(() => Settings.BombArming, v => Settings.BombArming = v);
            Settings.BombArming = false;
            var gun = Shot(Gun.Kind.Nuke);
            float contact = -1;
            gun.Ignited += point => contact = point.z;
            Assert.IsTrue(gun.Inject(Vector3.zero, Vector3.forward, Vector3.up, 1000));
            gun.Update(30, new[] { Ship(10) }, null);
            Assert.AreEqual(8f, contact, 0.001f);
        }

        [Test]
        public void MiningRadiusRestoresBroadSphereWithinFrame()
        {
            var rock = Ship(0);
            rock.HoldMiningRadius(true);
            float held = rock.BroadSphere(123, out _);
            rock.HoldMiningRadius(false);
            Assert.Greater(rock.BroadSphere(123, out _), held);
        }

        [Test]
        public void SweptCubeCatchesCrossing()
        {
            var gun = Shot();
            var t = Ship(0);
            t.radius = 20;
            Target hit = null;
            gun.Hit += (_, target, _) => hit = target;
            Assert.IsTrue(gun.Inject(Vector3.left * 30, Vector3.right, Vector3.up, 500));
            gun.Update(60, new[] { t }, null);
            Assert.AreSame(t, hit);
        }

        [Test]
        public void WideBeamEndsAtWall()
        {
            Wall();
            var gun = new Gun(new ItemData { index = 9, attrKeys = new[] { Gun.BeamRadiusAttr }, attrValues = new[] { 100 } }, Vector3.zero, false);
            gun.Hit += (_, _, _) => Assert.Fail("through wall");
            Assert.AreEqual(0, gun.TryFire(Vector3.zero, Quaternion.identity, false));
            gun.Update(16, new[] { Ship(100) }, null);
        }

        [Test]
        public void RumbleOverlapsShortenedPulse()
        {
            float ms = PhoneVibrator.EffectiveMs(110f, 0.35f, false);
            Assert.Greater(ms, 0);
            Assert.LessOrEqual(1000f * Haptics.RumbleInterval(ms), ms);
        }

        [Test]
        public void ReusedSlotRequiresNewReport()
        {
            PointDefense.Clear();
            var gun = Shot(Gun.Kind.Missile);
            try
            {
                var p = Vector3.forward * 50f;
                Assert.IsTrue(gun.Inject(p, Vector3.forward, Vector3.up, 500));
                IncomingMissiles.Report(gun, 0, p, Vector3.forward);
                Assert.IsTrue(PointDefense.Pick(Vector3.zero, 100, out _));
                gun.ShootDown(0);
                Assert.IsTrue(gun.Inject(p, Vector3.forward, Vector3.up, 500));
                Assert.IsFalse(PointDefense.Pick(Vector3.zero, 100, out _));
            }
            finally { gun.RemoveAll(); PointDefense.Clear(); }
        }

        [Test]
        public void RockBehindIsMissed()
        {
            Assert.AreEqual(-1f, Mining.RayToRock(Vector3.forward * 50, Vector3.forward, 10));
            Assert.AreEqual(0f, Mining.RayToRock(Vector3.zero, Vector3.forward, 10));
        }

        [Test]
        public void OlderLiveModelSurvivesNewerShot()
        {
            var gun = Shot(Gun.Kind.Missile);
            gun.owner = Ship(-10);
            var fx = ScriptableObject.CreateInstance<WeaponFx>();
            try
            {
                fx.projectile = Make();
                var rig = new GunRig(gun, fx, Make().transform, null, 0);
                Assert.AreEqual(0, gun.TryFire(Vector3.zero, Quaternion.identity, false));
                gun.Update(5, null, null);
                Assert.AreEqual(1, gun.TryFire(Vector3.zero, Quaternion.identity, false));
                Assert.AreSame(rig.Projectile(1), MissileWatch.Newest(gun.owner));
                gun.ShootDown(1);
                Assert.AreSame(rig.Projectile(0), MissileWatch.Newest(gun.owner));
            }
            finally { gun.RemoveAll(); Object.DestroyImmediate(fx); }
        }

        [Test]
        public void MenuPreservesExistingBlock()
        {
            float scale = Time.timeScale;
            bool pause = AudioListener.pause;
            var go = Make();
            go.SetActive(false);
            var w = go.AddComponent<WeaponSystem>();
            var nav = go.AddComponent<Navigation>();
            Set(nav, "weapons", w);
            try
            {
                w.Blocked = true;
                nav.OpenMenu(true, true);
                nav.CloseMenu();
                Assert.IsTrue(w.Blocked);
            }
            finally { nav.CloseMenu(); Time.timeScale = scale; AudioListener.pause = pause; }
        }

        [Test]
        public void DiagonalApproachIncludesCorner()
        {
            var nav = Make().AddComponent<Navigation>();
            var dir = Vector3.one.normalized;
            var rock = Ship(0);
            rock.isAsteroid = true;
            rock.transform.position = dir * (50f + 1.5f * (rock.radius + CruiseDrive.SweepRadius));
            // EditMode does not invoke Target.OnEnable for this object.
            bool register = !Target.All.Contains(rock);
            if (register) Target.All.Add(rock);
            try { Assert.Less((float)Call(nav, "AsteroidAheadUnits", Vector3.zero, dir, 1000f), float.MaxValue); }
            finally { if (register) Target.All.Remove(rock); }
        }

        [Test]
        public void HyperSettleLeavesReplacementSteeringIntact()
        {
            var go = Make();
            go.SetActive(false);
            var nav = go.AddComponent<Navigation>();
            var ship = go.AddComponent<ShipController>();
            Set(nav, "ship", ship);
            typeof(Navigation).GetProperty("HyperSettling").SetValue(nav, new Navigation.Target());
            Set(nav, "settleSteer", (System.Func<Vector3>)(() => Vector3.left));
            var next = new Navigation.Target { fixedPosition = Vector3.forward };
            nav.SetAutopilot(next);
            Assert.AreEqual(false, Call(nav, "UpdateHyperSettle", 6000f));
            Assert.IsNull(nav.HyperSettling);
            Assert.AreSame(next, nav.AutopilotTarget);
            Assert.AreEqual(Vector3.forward, ship.autopilotTarget());
        }

        [Test]
        public void PlanetRunRechecksJumpBlock()
        {
            var go = Make();
            go.SetActive(false);
            var nav = go.AddComponent<Navigation>();
            Set(nav, "ship", go.AddComponent<ShipController>());
            Set(nav, "layout", new GoF2Remake.World.OrbitLayout());
            var drive = new CruiseDrive(0, 100, 1000, 0, 0, false);
            drive.Engage();
            typeof(Navigation).GetProperty("Drive").SetValue(nav, drive);
            typeof(Navigation).GetProperty("RunPlanet").SetValue(nav, new Navigation.Target());
            typeof(Navigation).GetProperty("RunGoal").SetValue(nav, Vector3.forward);
            bool checkedBlock = false;
            nav.JumpsBlocked = () => checkedBlock = true;
            nav.JumpRefusalText = () => "blocked";
            Call(nav, "UpdatePlanetRun");
            Assert.IsTrue(checkedBlock);
            Assert.IsFalse(nav.LeavingInterstellar);
            Assert.IsNull(nav.RunPlanet);
        }

        [Test]
        public void SurfaceRaysOnlyEnterInward()
        {
            var o = Make().AddComponent<Obstacle>();
            o.volumes.Add(CollisionVolume.Box(Vector3.zero, Vector3.one));
            o.volumes.Add(CollisionVolume.Sphere(Vector3.zero, 1f));
            Assert.IsFalse(o.RayInto(Vector3.right, Vector3.right));
            Assert.IsFalse(o.RayInto(Vector3.right, Vector3.up));
            Assert.IsTrue(o.RayInto(Vector3.right, Vector3.left));
        }

        [Test]
        public void RayFindsThinVolume()
        {
            var o = Make().AddComponent<Obstacle>();
            o.volumes.Add(CollisionVolume.Box(Vector3.right * 5000, Vector3.one));
            o.volumes.Add(CollisionVolume.Box(Vector3.right * 5, Vector3.one * 0.5f));
            Assert.IsTrue(o.RayInto(Vector3.zero, Vector3.right));
        }

        [Test]
        public void NearestFaceUsesActualDistance()
        {
            var o = Make().AddComponent<Obstacle>();
            o.volumes.Add(CollisionVolume.Box(Vector3.zero, new Vector3(10, 1, 10)));
            Assert.IsTrue(o.RayInto(new Vector3(9, 0.5f, 0), Vector3.down));
        }

        [Test]
        public void AnimationCountsMultipleWraps()
        {
            var a = Make().AddComponent<PartAnimation>();
            a.loopStartMs = 50;
            Set(a, "lengthMs", 100f);
            Set(a, "timeMs", 75f);
            Call(a, "Advance", 80f);
            Assert.AreEqual(2, a.Loops);
        }

        [Test]
        public void SphereWindingFacesOutward()
        {
            var mesh = PlanetMeshes.WrappedSphere(1);
            var v = mesh.vertices;
            var t = mesh.triangles;
            Assert.IsNotEmpty(t);
            for (int i = 0; i < t.Length; i += 3)
            {
                var a = v[t[i]];
                var b = v[t[i + 1]];
                var c = v[t[i + 2]];
                Assert.Greater(Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c), 0f);
            }
        }
    }
}
