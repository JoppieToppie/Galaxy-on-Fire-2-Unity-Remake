using System.Collections.Generic;
using System.IO;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes19Tests : SandboxTest
    {
        const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;
        const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;

        [Test]
        public void MissingModelUsesDefaultProbe()
        {
            var go = new GameObject();
            try
            {
                go.AddComponent<ShipController>();
                var collision = go.AddComponent<PlayerCollision>();
                float radius = (float)typeof(PlayerCollision).GetMethod("ProbeRadius", Instance).Invoke(collision, null);
                Assert.AreEqual(20f / 3f, radius, .001f);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ControlReleasePreservesOtherJam()
        {
            var go = new GameObject();
            try
            {
                var target = go.AddComponent<Target>();
                target.jammedUntil = Time.time + 20f;
                target.controlUntil = Time.time + 5f;
                typeof(PlayerDevices).GetMethod("Unjam", Static).Invoke(null, new object[] { target });
                Assert.IsFalse(target.Controlled);
                Assert.IsTrue(target.Jammed);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void StormCarriesPartialIntervals()
        {
            var due = typeof(PlayerDevices).GetMethod("StrikeDue", Static);
            object[] args = { 0f, 60f };
            int strikes = 0;
            for (int i = 0; i < 12; i++)
            {
                args[0] = (float)args[0] + 25f;
                while ((bool)due.Invoke(null, args)) strikes++;
            }
            Assert.AreEqual(5, strikes);
        }

        [Test]
        public void ShieldSpendIsNotAHitAndNewLoadoutResetsResistance()
        {
            var go = new GameObject();
            try
            {
                var health = go.AddComponent<PlayerHealth>();
                var target = go.AddComponent<Target>();
                target.hitpoints = new Hitpoints(100, 100);
                typeof(PlayerHealth).GetProperty("Target").SetValue(health, target);
                var refresh = typeof(PlayerHealth).GetMethod("ApplyShieldResistances", Instance);
                refresh.Invoke(health, new object[] { new ItemData { attrKeys = new[] { 183 }, attrValues = new[] { 40 } } });
                Assert.AreEqual(.4f, health.Hp.energyResistance, .001f);
                refresh.Invoke(health, new object[] { new ItemData() });
                Assert.AreEqual(0f, health.Hp.energyResistance);
                bool hit = false;
                health.Hit += () => hit = true;
                var tick = typeof(PlayerHealth).GetMethod("Tick", Instance);
                tick.Invoke(health, new object[] { 0f });
                health.Hp.shield -= 10f;
                tick.Invoke(health, new object[] { 16f });
                Assert.IsFalse(hit);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void IntroCatchUpKeepsQueuedLocalLines()
        {
            var radio = new Radio(new List<RadioLine> { new RadioLine(), new RadioLine(), new RadioLine() }) { Remote = true };
            radio.ShowRemote(1);
            radio.ShowRemote(2);
            radio.CatchUp(2, 3, preservePlayback: true);
            Assert.IsTrue(radio.Over(0));
            Assert.IsFalse(radio.Over(1));
            Assert.IsFalse(radio.Over(2));
        }

        [Test]
        public void RadioIndexDoesNotImplyCompletion()
        {
            var radio = new Radio(new List<RadioLine> { new RadioLine(), new RadioLine(), new RadioLine() }) { Remote = true };
            radio.CatchUp(2);
            Assert.IsFalse(radio.Triggered(0));
            radio.ShowRemote(0);
            Assert.IsTrue(radio.Triggered(0));
            Assert.IsFalse(radio.Over(0));
            radio.CatchUp(2, 1);
            Assert.IsTrue(radio.Over(0));
            Assert.IsFalse(radio.Over(1));
        }

        [Test]
        public void RestoreCancelsBreakImmediately()
        {
            var spec = new CustomShieldLook { breakMs = 900f, restoreMs = 600f };
            var s = ShieldLook.State.Fresh;
            ShieldLook.Step(ref s, spec, 1f, 0f);
            ShieldLook.Step(ref s, spec, 0f, 10f);
            Assert.AreEqual(ShieldLook.Event.Restored, ShieldLook.Step(ref s, spec, 1f, 20f));
            Assert.AreEqual(0f, ShieldLook.ColorAt(s, spec, 1f, out _).w);
            ShieldLook.Step(ref s, spec, 1f, 500f);
            Assert.Less(ShieldLook.ColorAt(s, spec, 1f, out _).w, spec.opacity);
        }

        [Test]
        public void ExternalFlightClearsSlides()
        {
            var go = new GameObject();
            try
            {
                var ship = go.AddComponent<ShipController>();
                ship.useBuiltInInput = false;
                ship.externalControl = true;
                typeof(ShipController).GetProperty("StrafeSlide").SetValue(ship, Vector3.right);
                typeof(ShipController).GetMethod("Update", Instance).Invoke(ship, null);
                Assert.AreEqual(Vector3.zero, ship.StrafeSlide);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void AftTargetStartsTurn()
        {
            var method = typeof(ShipController).GetMethod("AutopilotDirection", Static);
            var to = (Vector3)method.Invoke(null, new object[] { Vector3.forward, Vector3.right, Vector3.back });
            Assert.Greater(to.x, 0f);
            Assert.Less(to.z, 0f);
        }

        [Test]
        public void FailedPresetWriteRestoresSlot()
        {
            var reset = typeof(ShipPresets).GetMethod("ResetStatics", Static);
            reset.Invoke(null, null);
            try
            {
                Directory.CreateDirectory(SaveFolder.PresetsPath);
                var write = typeof(ShipPresets).GetMethod("Write", Static);
                Assert.IsFalse((bool)write.Invoke(null, new object[] { 0, new ShipPresets.Preset { ship = 10 } }));
                Assert.IsNull(ShipPresets.Get(0));
            }
            finally { reset.Invoke(null, null); }
        }

        [Test]
        public void EmptyAmmoRemainsEmpty()
        {
            var amount = typeof(ShipPresets).GetMethod("LoadedAmount", Static);
            Assert.AreEqual(0, amount.Invoke(null, new object[] { new ItemData { type = "secondary" }, 0 }));
            Assert.AreEqual(1, amount.Invoke(null, new object[] { new ItemData { type = "equipment" }, 0 }));
        }

        [Test]
        public void GateEscortsStartBehindLeaders()
        {
            var state = Random.state;
            try
            {
                for (int seed = 0; seed < 64; seed++)
                {
                    Random.InitState(seed);
                    var ships = TrafficPlan.GateConvoy(new Database(), new SystemData(), Vector3.zero, Vector3.forward, Vector3.right, false);
                    if (ships.FindAll(s => s.freighter).Count != 2) continue;
                    foreach (var s in ships) if (!s.freighter)
                    {
                        Assert.AreEqual(s.escortLeader.position + s.escortOffset, s.position);
                        foreach (var freighter in ships) if (freighter.freighter)
                            Assert.GreaterOrEqual(Vector3.Distance(s.position, freighter.position), 3000f);
                    }
                    return;
                }
                Assert.Fail("No two-freighter convoy");
            }
            finally { Random.state = state; }
        }

        [Test]
        public void EscortReferenceAndOffsetSurviveTransfer()
        {
            var spec = new ProxySpec { escortRef = 12, spec = new SpawnSpec { escortOffset = new Vector3(1, 2, 3) } };
            var copy = ProxySpec.Decode(spec.Encode());
            Assert.AreEqual(12UL, copy.escortRef);
            Assert.AreEqual(spec.spec.escortOffset, copy.spec.escortOffset);
        }

        [Test]
        public void GuardsClearDisplacedOutpost()
        {
            var host = new SpawnSpec { position = Vector3.one * 10000f, hitRadius = 7500f };
            var method = typeof(TrafficPlan).GetMethod("GuardPosition", Static);
            foreach (var offset in new[] { Vector3.zero, Vector3.one, Vector3.right * 15000f })
            {
                var p = (Vector3)method.Invoke(null, new object[] { host, offset });
                Assert.Greater(Vector3.Distance(host.position, p), host.hitRadius);
            }
        }

        [Test]
        public void LargeAimStepSettles()
        {
            var root = new GameObject();
            try
            {
                var barrel = new GameObject().transform;
                barrel.SetParent(root.transform, false);
                var aim = new TurretAim(root.transform, barrel);
                var step = typeof(TurretAim).GetMethod("StepOriginal", Instance);
                var point = Quaternion.Euler(0f, 4.39f, 0f) * Vector3.forward;
                step.Invoke(aim, new object[] { point, 100f });
                Assert.IsTrue((bool)step.Invoke(aim, new object[] { point, 100f }));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void GuidanceRefusesTurretView()
        {
            var go = new GameObject();
            try
            {
                var system = go.AddComponent<WeaponSystem>();
                var turret = go.AddComponent<PlayerTurret>();
                var field = typeof(WeaponSystem).GetField("liberator", Instance);
                field.SetValue(system, System.Activator.CreateInstance(field.FieldType, true));
                typeof(PlayerTurret).GetField("weapons", Instance).SetValue(turret, system);
                turret.SetTurretView(true);
                Assert.IsFalse(turret.InTurretView);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void NestedRemovalDoesNotRepeatDeviceHit()
        {
            var root = new GameObject();
            var targets = new List<Target>();
            try
            {
                var devices = root.AddComponent<PlayerDevices>();
                for (int i = 0; i < 3; i++)
                {
                    var go = new GameObject();
                    go.transform.SetParent(root.transform);
                    var target = go.AddComponent<Target>();
                    target.isShip = target.hostileToPlayer = true;
                    if (!Target.All.Contains(target)) Target.All.Add(target);
                    targets.Add(target);
                }
                int hits = 0;
                targets[2].SlowBy = (ms, factor, turn) =>
                {
                    hits++;
                    Target.All.Remove(targets[0]);
                    Target.All.Remove(targets[1]);
                };
                var entry = new PlayerDevices.Entry { item = new ItemData(), rules = new Device(0, Device.Type.AreaEmp, 100, 100) };
                typeof(PlayerDevices).GetMethod("Slow", Instance).Invoke(devices, new object[] { entry, Vector3.zero, 1f, null });
                Assert.AreEqual(1, hits);
            }
            finally
            {
                foreach (var target in targets) Target.All.Remove(target);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void RebuildReleasesSteeringAndResetsGroup()
        {
            var go = new GameObject();
            var system = go.AddComponent<WeaponSystem>();
            var fx = typeof(WeaponSystem).GetField("fxRoot", Instance);
            try
            {
                var ship = go.GetComponent<ShipController>();
                ship.steeringLocked = true;
                var field = typeof(WeaponSystem).GetField("liberator", Instance);
                var rig = System.Activator.CreateInstance(field.FieldType, true);
                var gun = new Gun(new ItemData(), 1f, 10f, 1, 100f, 1f);
                rig.GetType().GetField("visuals").SetValue(rig, new GunRig(gun, null, go.transform, go.transform));
                field.SetValue(system, rig);
                typeof(WeaponSystem).GetProperty("PrimaryGroup").SetValue(system, 2);
                system.Rebuild(new Database(), 0, new List<ItemStack>());
                Assert.IsFalse(system.SteeringMissile);
                Assert.IsFalse(ship.steeringLocked);
                Assert.AreEqual(0, system.PrimaryGroup);
            }
            finally
            {
                if (fx.GetValue(system) is Transform root) Object.DestroyImmediate(root.gameObject);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TexturelessEffectKeepsColor()
        {
            var shader = Shader.Find("Unlit/Color");
            if (shader == null) Assert.Ignore("Unlit/Color unavailable");
            var mat = new Material(shader) { color = Color.red };
            try { Assert.AreEqual(Color.red, WeaponTint.Tinted(mat, Color.blue).color); }
            finally { Object.DestroyImmediate(mat); }
        }
    }
}
