// RadarProjectionTests.cs
// The radar's batched screen projection (RadarProjection, CombatRadar's lock loop and AutoSalvage): the Burst job and the
// one-by-one path give CombatRadar.ScreenView.OnScreen's screen point and on-screen flag exactly, float for float, so the
// lock picked from them is the same whichever path ran. Random points and the hard ones: behind the camera, in the camera
// plane (w = 0), on the frustum's edge, a skipped slot (NaN); a perspective, a turned and inset one, an orthographic view.

using GoF2Remake.Flight;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class RadarProjectionTests
    {
        static Matrix4x4 WorldToCamera(Vector3 at, Quaternion turn) => Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(at, turn, Vector3.one).inverse;

        // Each view's camera position and turn (it looks along turn * forward).
        static readonly Vector3[] At = { Vector3.zero, new Vector3(123.4f, -56f, 7890f), new Vector3(10f, 20f, -30f) };
        static readonly Quaternion[] Turn = { Quaternion.identity, Quaternion.Euler(13f, 250f, -7f), Quaternion.Euler(0f, 30f, 0f) };

        static CombatRadar.ScreenView[] Views() => new[]
        {
            new CombatRadar.ScreenView(Matrix4x4.Perspective(60f, 16f / 9f, 0.3f, 50000f) * WorldToCamera(At[0], Turn[0]),
                                       new Rect(0f, 0f, 1920f, 1080f), 1920f, 1080f),
            new CombatRadar.ScreenView(Matrix4x4.Perspective(75f, 4f / 3f, 0.1f, 100000f) * WorldToCamera(At[1], Turn[1]),
                                       new Rect(100f, 50f, 800f, 600f), 1024f, 768f),
            new CombatRadar.ScreenView(Matrix4x4.Ortho(-50f, 50f, -30f, 30f, 0.1f, 1000f) * WorldToCamera(At[2], Turn[2]),
                                       new Rect(0f, 0f, 1280f, 720f), 1280f, 720f),
        };

        static void Fill(RadarProjection projection, int v)
        {
            var rnd = new System.Random(1234 + v);
            float R(float range) => (float)(rnd.NextDouble() * 2.0 - 1.0) * range;
            projection.Clear();
            for (int i = 0; i < 400; i++) projection.Add(new Vector3(R(3000f), R(3000f), R(9000f)));
            for (int i = 0; i < 200; i++) projection.Add(At[v] + Turn[v] * new Vector3(R(40f), R(25f), 1f + Mathf.Abs(R(900f))));   // ahead
            projection.Add(new Vector3(5f, 3f, 0f));             // the first view's camera plane: w = 0
            projection.Add(new Vector3(0f, 0f, -100f));          // behind the first view
            float tx = Mathf.Tan(30f * Mathf.Deg2Rad) * 16f / 9f * 100f, ty = Mathf.Tan(30f * Mathf.Deg2Rad) * 100f;
            projection.Add(new Vector3(tx, ty, 100f));           // the first view's top right corner
            projection.Add(new Vector3(-tx, -ty, 100f));         // and bottom left
            projection.Add(new Vector3(tx * 1.0000001f, 0f, 100f));
            projection.Skip();
        }

        static void Same(float a, float b, string what) =>
            Assert.IsTrue(a == b || (float.IsNaN(a) && float.IsNaN(b)), $"{what}: {a:R} vs {b:R}");

        [TestCase(true)]
        [TestCase(false)]
        public void MatchesOnScreen(bool job)
        {
            var projection = new RadarProjection();
            try
            {
                var views = Views();
                for (int v = 0; v < views.Length; v++)
                {
                    Fill(projection, v);
                    Assert.Greater(projection.Count, RadarProjection.JobThreshold);
                    projection.Project(views[v], job);
                    int on = 0;
                    for (int i = 0; i < projection.Count; i++)
                    {
                        bool expected = views[v].OnScreen(projection.Point(i), out var e);
                        bool got = projection.OnScreen(i, out var p);
                        Assert.AreEqual(expected, got, $"view {v} point {i} on screen");
                        Same(e.x, p.x, $"view {v} point {i} x");
                        Same(e.y, p.y, $"view {v} point {i} y");
                        Same(e.z, p.z, $"view {v} point {i} w");
                        if (got) on++;
                    }
                    Assert.Greater(on, 0, $"view {v}: some points on the screen");
                    Assert.Less(on, projection.Count, $"view {v}: some points off it");
                }
            }
            finally { projection.Dispose(); }
        }

        [Test]
        public void SkippedSlotIsNeverOnScreen()
        {
            var projection = new RadarProjection();
            try
            {
                int slot = projection.Skip();
                projection.Project(Views()[0]);
                Assert.IsFalse(projection.OnScreen(slot, out _));
                projection.Project(Views()[0], true);
                Assert.IsFalse(projection.OnScreen(slot, out _));
            }
            finally { projection.Dispose(); }
        }
    }
}
