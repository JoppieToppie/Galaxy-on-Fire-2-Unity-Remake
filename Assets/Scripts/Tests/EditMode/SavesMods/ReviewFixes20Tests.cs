using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GoF2Remake.Tests
{
    public class ReviewFixes20Tests : SavesModsTest
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

        [Test]
        public void MaterialSlotsShareOneOwnedCopy()
        {
            var go = new GameObject();
            var hot = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "engine_boost" };
            var plain = new Material(hot) { name = "paint" };
            try
            {
                hot.SetOverrideTag(ModMaterials.DamageEmbersTag, "1");
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = new[] { hot, plain };
                DamageEmbers.Add(go, new[] { "engine" });
                EngineMaterialGlow.Add(go, new[] { "engine" }, new[] { "boost" });
                var damage = go.GetComponent<DamageEmbers>();
                typeof(DamageEmbers).GetMethod("Setup", Instance).Invoke(damage, null);
                var copy = renderer.sharedMaterials[0];
                Assert.AreNotSame(hot, copy);
                var glow = go.GetComponent<EngineMaterialGlow>();
                typeof(EngineMaterialGlow).GetMethod("Setup", Instance).Invoke(glow, null);
                Assert.AreSame(copy, renderer.sharedMaterials[0]);
                Assert.AreSame(plain, renderer.sharedMaterials[1]);
                var records = (IList)typeof(EngineMaterialGlow).GetField("glowing", Instance).GetValue(glow);
                Assert.AreEqual(1, records.Count);
                foreach (string flag in new[] { "engine", "boost" })
                    Assert.IsTrue((bool)records[0].GetType().GetField(flag).GetValue(records[0]));
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(hot); Object.DestroyImmediate(plain); }
        }

        [Test]
        public void ReenabledFlamesForgetSpin()
        {
            var go = new GameObject();
            try
            {
                var flame = go.AddComponent<EngineFlame>();
                typeof(EngineFlame).GetField("hasLastTurn", Instance).SetValue(flame, true);
                typeof(EngineFlame).GetProperty("Spin").SetValue(flame, Vector3.one);
                flame.enabled = false;
                go.transform.Rotate(0, 5, 0);
                flame.enabled = true;
                typeof(EngineFlame).GetMethod("OnEnable", Instance).Invoke(flame, null);
                Assert.IsFalse((bool)typeof(EngineFlame).GetField("hasLastTurn", Instance).GetValue(flame));
                Assert.AreEqual(Vector3.zero, flame.Spin);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void IgnoreDanglingKeyTime()
        {
            var channel = new EngineChannel { keys = new[] { 0f, 1f, 100f } };
            Assert.AreEqual(1f, channel.Sample(150f));
        }

        [Test]
        public void SmokeContainsOnlyLiveParticles()
        {
            var trails = new Es2Trails(new ModShipKits.EngineTrail { kind = "smoke" });
            trails.Step(.5f, 1f, 1f, Color.white, Vector3.zero, 0f, false, true);
            foreach (var e in trails.emitters)
                Assert.IsTrue(e.particles.All(p => p.age < Mathf.Max(p.life, 1e-5f)));
        }

        [Test]
        public void BurstClockKeepsRemainder()
        {
            var go = new GameObject();
            try
            {
                var particles = go.AddComponent<ForkParticles>();
                particles.Init(new CustomForkEmitter { life = new[] { 5f }, burstEvery = new[] { .05f }, burstCount = new[] { 1, 1 }, max = 1000 });
                for (int i = 0; i < 30; i++) particles.Step(1f / 30f);
                Assert.That(particles.Count, Is.InRange(19, 20));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void DenseReadableHullUsesConservativeBounds()
        {
            var go = new GameObject("hull");
            var mesh = new Mesh();
            try
            {
                mesh.vertices = new Vector3[33000];
                mesh.bounds = new Bounds(Vector3.zero, new Vector3(40, 6, 6));
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                Assert.IsTrue(ModCapitalShips.Measure(go, Quaternion.identity).Any(box => box.Contains(new Vector3(17, 1, 1))));
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void LongFacesCoverMiddleSlices()
        {
            var go = new GameObject("hull");
            var mesh = new Mesh();
            try
            {
                mesh.vertices = new[] { new Vector3(-20,-3,0), new Vector3(-20,3,0), new Vector3(20,-3,0), new Vector3(20,3,0) };
                mesh.triangles = new[] { 0, 1, 2, 2, 1, 3 };
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                Assert.IsTrue(ModCapitalShips.Measure(go, Quaternion.identity).Any(box => box.Contains(Vector3.zero)));
                mesh.UploadMeshData(true);
                Assert.IsTrue(ModCapitalShips.Measure(go, Quaternion.identity).Any(box => box.Contains(Vector3.zero)));
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void MarkerNamesAndCoordinates()
        {
            Assert.IsFalse(ModInteriors.TryMarkerNumber("visitor_sign", "visitor", out _));
            Assert.IsFalse(ModInteriors.TryMarkerNumber("visitor_1door", "visitor", out _));
            Assert.IsTrue(ModInteriors.TryMarkerNumber("Visitor_12", "visitor", out int index));
            Assert.AreEqual(12, index);
            WriteMod("bar", "bar", "1", "", (ModInteriors.File,
                "[{'id':'bar','type':'bar','model':'room.glb','markers':{'visitor_1':[0,{},0]}}]"), ("room.glb", "dummy"));
            ScanAndEnable("bar");
            Assert.DoesNotThrow(() => ModInteriors.All().ToList());
            StringAssert.Contains("finite number", AllMessages(Installed("bar")));
        }

        [Test]
        public void SpecialMountsAndBuildTokens()
        {
            var kit = new ModShipKits.Kit { slots = { "front" } };
            kit.parts.Add(new ModShipKits.Part { id = "nose", slot = "front", mounts = { new WeaponMount { slotType = 7 } } });
            var build = new ModShipKits.Build();
            build.parts["front"] = "nose";
            var c = new CustomShipData { mounts = new List<WeaponMount> { new WeaponMount { slotType = 6 } } };
            CollectionAssert.AreEquivalent(new[] { 6, 7 }, ModShipKits.MountsFor(c, kit, build).Select(m => m.slotType));
            Assert.Throws<ModJsonException>(() => ModShipKits.ReadPalette(JArray.Parse("[{'id':'a;b','color':'#ff0000'}]"), "kit"));
            Assert.IsFalse(ModShipKits.ParseShipCopy("hull#ship=abc", out _, out _, out _));
            Assert.IsTrue(ModShipKits.ParseShipCopy("hull#ship=0", out _, out _, out _));
        }

        [Test]
        public void InvalidKitsDoNotHideLaterKits()
        {
            void Kit(string id, string anchor, string extra)
            {
                string text = "[{'id':'kit','parts':[{'id':'wing','slot':'wings','model':'part.glb'" + anchor + "}]" + extra + "}]";
                WriteMod(id, id, "1", "", (ModShipKits.File, text), ("part.glb", "dummy"));
            }
            Kit("anchor", ",'anchors':{'p':[0,{},1]}", "");
            Kit("slots", "", ",'slots':['wings','Wings']");
            Kit("trail", "", ",'trails':[{'id':'smoke','kind':'smoke','mesh':{'positions':[0,0,0,0],'uv':[0,0],'normals':[0,0,1],'indices':[0,0,0]}}]");
            Kit("good", "", "");
            ScanAndEnable("anchor", "slots", "trail", "good");
            Assert.IsTrue(ModShipKits.All().Any(k => k.mod.Id == "good"));
            StringAssert.Contains("finite number", AllMessages(Installed("anchor")));
            StringAssert.Contains("duplicate slot", AllMessages(Installed("slots")));
            StringAssert.Contains("per position", AllMessages(Installed("trail")));
        }

        [Test]
        public void InvalidSoundAndTrailVectors()
        {
            var mod = Open(WriteMod("effects", "effects"));
            var rule = JObject.Parse("{'sound':{'shot':{'file':'sound.wav','pitch':[{},1]}}}");
            Assert.Throws<ModJsonException>(() => ModShipSounds.ParseWeapon(rule, mod, "file"));
            var method = typeof(ModWeapons).GetMethod("TrailColour", Static);
            var failure = Assert.Throws<TargetInvocationException>(() => method.Invoke(null, new object[] { JArray.Parse("[{},0,0]") }));
            Assert.IsInstanceOf<ModJsonException>(failure.InnerException);
            Assert.AreEqual(Color.red, method.Invoke(null, new object[] { JArray.Parse("[1,0,0]") }));
        }
    }
}
