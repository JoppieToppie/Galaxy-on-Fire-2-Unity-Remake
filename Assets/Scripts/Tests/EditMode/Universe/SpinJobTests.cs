// SpinJobTests.cs
// Feature: from Spin.JobFrom enabled spins on, Spin.Step turns them in a Burst transform job; it must give what the managed
// Transform.Rotate(degreesPerSecond * dt, Space.Self) gives, skip zero-rate rocks, follow membership changes and free its
// native arrays once no spin is left.

using System.Collections.Generic;
using System.Reflection;
using GoF2Remake.Visuals;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class SpinJobTests
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        readonly List<GameObject> made = new List<GameObject>();
        readonly List<bool> expected = new List<bool>();
        readonly List<Spin> spins = new List<Spin>();
        readonly List<Transform> twins = new List<Transform>();

        // Edit mode doesn't run a plain MonoBehaviour's OnEnable / OnDisable: call them as Play mode would.
        static void Call(Spin s, string message) => typeof(Spin).GetMethod(message, Any).Invoke(s, null);
        static bool Registered(Spin s) => (int)typeof(Spin).GetField("index", Any).GetValue(s) >= 0;

        [TearDown]
        public void TearDown()
        {
            foreach (var s in spins) if (s != null && Registered(s)) Call(s, "OnDisable");
            foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
            made.Clear(); spins.Clear(); twins.Clear(); expected.Clear();
        }

        void Make(int count)
        {
            var parent = new GameObject("SpinParent");
            made.Add(parent);
            parent.transform.rotation = Quaternion.Euler(10f, 20f, 30f);
            for (int i = 0; i < count; i++)
            {
                var start = Quaternion.Euler(i * 17f, i * 31f, i * 7f);
                var rate = i % 5 == 0 ? Vector3.zero : new Vector3((i % 3 - 1) * 5.7f, (i % 2 == 0 ? 1 : -1) * 3f + i, (i % 4 - 2) * 2.3f);
                var go = new GameObject("Rock " + i);
                made.Add(go);
                if (i % 2 == 1) go.transform.SetParent(parent.transform, false);
                go.transform.localRotation = start;
                var s = go.AddComponent<Spin>();
                s.degreesPerSecond = rate;
                if (!Registered(s)) Call(s, "OnEnable");
                spins.Add(s);
                expected.Add(true);
                Assert.IsTrue(Registered(s));

                var twin = new GameObject("Twin " + i).transform;
                made.Add(twin.gameObject);
                twin.localRotation = start;
                twins.Add(twin);
            }
        }

        void StepBoth(float dt)
        {
            Spin.Step(dt);
            for (int i = 0; i < spins.Count; i++)
            {
                Assert.AreEqual(expected[i], Registered(spins[i]));
                if (!expected[i]) continue;
                var d = spins[i].degreesPerSecond;
                if (d.x != 0f || d.y != 0f || d.z != 0f) twins[i].Rotate(d * dt, Space.Self);
            }
        }

        void AssertSame()
        {
            for (int i = 0; i < spins.Count; i++)
            {
                Quaternion a = spins[i].transform.localRotation, b = twins[i].localRotation;
                for (int c = 0; c < 4; c++) Assert.AreEqual(b[c], a[c], 1e-5f, $"rock {i} component {c}");
            }
        }

        [Test]
        public void JobMatchesManagedRotate()
        {
            Make(Spin.JobFrom + 8);
            for (int k = 0; k < 5; k++) StepBoth(0.016f + k * 0.01f);
            AssertSame();
        }

        [Test]
        public void ZeroRateRocksStayPut()
        {
            Make(Spin.JobFrom + 4);
            var before = spins[0].transform.localRotation;   // (rock 0 has no rate)
            Spin.Step(0.5f);
            Assert.AreEqual(before, spins[0].transform.localRotation);
        }

        [Test]
        public void FollowsMembershipChangesAndFreesWhenEmpty()
        {
            Make(Spin.JobFrom + 12);
            StepBoth(0.02f);
            // swaps the list (28 -> 19, still the job): the job's copy is rebuilt
            for (int i = 1; i < spins.Count; i += 3)
            {
                Call(spins[i], "OnDisable");
                expected[i] = false;
            }
            StepBoth(0.03f);
            Call(spins[1], "OnEnable");
            expected[1] = true;
            Assert.IsTrue(Registered(spins[1]));
            StepBoth(0.025f);
            AssertSame();

            foreach (var s in spins) if (Registered(s)) Call(s, "OnDisable");
            Assert.IsFalse(Created("transforms"), "TransformAccessArray kept with no spins");
            Assert.IsFalse(Created("rates"), "rates kept with no spins");
        }

        static bool Created(string field)
        {
            object value = typeof(Spin).GetField(field, Any).GetValue(null);
            var p = value.GetType().GetProperty("isCreated") ?? value.GetType().GetProperty("IsCreated");
            return (bool)p.GetValue(value);
        }
    }
}
