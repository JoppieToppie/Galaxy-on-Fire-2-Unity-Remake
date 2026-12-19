// WormholeOpticsTests.cs
// Feature: the spherical wormhole (Options > Cosmetics "Wormhole", Settings.SeamlessWormhole): the light's way through it
// (Data.WormholeOptics: the wormhole of the film Interstellar, arXiv:1502.03809; checked against a step by step integration of
// the same space) and the clock of the flight through it (Data.WormholeTimeline).

using GoF2Remake.Data;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class WormholeOpticsTests
    {
        const double Film = 0.005;   // the film's throat (half its length, mouth radii)

        /// <summary>The ray followed in small steps: l'' = b^2 r' / r^3, phi' = b / r^2.</summary>
        static bool March(double l, double a, double theta, out double end)
        {
            double R(double x) => 1 + WormholeOptics.Swell(System.Math.Abs(x) - a);
            double Slope(double x) => System.Math.Sign(x) * WormholeOptics.Slope(System.Math.Abs(x) - a);
            double b = R(l) * System.Math.Sin(theta), v = -System.Math.Cos(theta);
            double Pull(double x) => b * b * Slope(x) / System.Math.Pow(R(x), 3);
            end = 0;
            while (System.Math.Abs(l) < 3000 + a)
            {
                // (short steps where the sphere begins to swell: the ring of bent space is a few hundredths wide)
                double h = System.Math.Min(2e-3 * R(l), 0.25 * System.Math.Max(System.Math.Abs(System.Math.Abs(l) - a), 2e-3) + 2e-4);
                double v1 = v + Pull(l) * h / 2, l1 = l + v * h / 2;   // the midpoint rule
                end += b / (R(l1) * R(l1)) * h;
                l += v1 * h;
                v += Pull(l1) * h;
            }
            end += b / R(l);
            return l < 0;
        }

        [TestCase(5.0, Film)] [TestCase(1.2, Film)] [TestCase(0.3, Film)] [TestCase(Film, Film)] [TestCase(3.0, 8.0)] [TestCase(0.0, 8.0)] [TestCase(9.5, 8.0)]
        public void TheRaysGoWhereAStepByStepIntegrationSendsThem(double l, double a)
        {
            for (double theta = 0.03; theta < 3.12; theta += 0.071)
            {
                double b = (1 + WormholeOptics.Swell(l - a)) * System.Math.Sin(theta);
                if (System.Math.Abs(b - 1) < 0.004) continue;   // (winding round the edge: no use comparing)
                bool through = WormholeOptics.Trace(l, a, theta, out double end);
                bool marched = March(l, a, theta, out double stepped);
                Assert.AreEqual(marched, through, $"through, theta {theta:F2}");
                Assert.AreEqual(stepped, end, 1e-3 * System.Math.Max(1, stepped), $"theta {theta:F2}");
            }
        }

        [Test]
        public void TheSpaceIsThePapersWithTheFilmsNumbers()
        {
            // arXiv:1502.03809 eq. 5 and 7: W = 1.42953 M, the film's W = 0.05 mouth radii and 2 a = 0.01
            Assert.AreEqual(0.05, WormholeOptics.LensingWidth, 1e-12);
            Assert.AreEqual(0.05 / 1.42953, WormholeOptics.Mass, 1e-12);
            Assert.AreEqual(0.005f, WormholeTimeline.ThroatSeen, 1e-9f);
            double M = WormholeOptics.Mass;
            foreach (double s in new[] { 1e-4, 0.01, 0.2, 3.0, 50.0 })
            {
                double x = 2 * s / (System.Math.PI * M);
                Assert.AreEqual(M * (x * System.Math.Atan(x) - 0.5 * System.Math.Log(1 + x * x)), WormholeOptics.Swell(s), 1e-9 * (1 + s), $"r - 1 at {s}");
                Assert.AreEqual(2 / System.Math.PI * System.Math.Atan(x), WormholeOptics.Slope(s), 1e-12, $"dr / dl at {s}");
            }
            Assert.AreEqual(0, WormholeOptics.Swell(-0.5), "a cylinder inside the throat");
            Assert.AreEqual(1f, WormholeOptics.Radius(0.004f, (float)Film));
        }

        [Test]
        public void TheBallShowsAllOfTheOtherSkyAsAMirroredOneWould()
        {
            const double l = 5.0;
            double mouth = WormholeOptics.MouthAngle((float)l, (float)Film), last = -1;
            for (double share = 0.0; share < 0.999; share += 0.02)
            {
                Assert.IsTrue(WormholeOptics.Trace(l, Film, mouth * share, out double end));
                Assert.Greater(end, last, $"further round toward the rim, at {share:F2}");
                last = end;
                // a mirrored ball seen from far off shows the direction twice as far round as the place on it is; this one
                // a little more (its camera isn't far off, and the rim bends on)
                if (share < 0.7) Assert.That(end, Is.InRange(2 * System.Math.Asin(share) - 0.01, 2 * System.Math.Asin(share) + 0.2), $"at {share:F2}");
            }
            WormholeOptics.Trace(l, Film, mouth * 0.97, out double nearRim);
            Assert.Greater(nearRim, System.Math.PI - 0.05, "all of it, what lies behind the far mouth too, before the rim");
        }

        [Test]
        public void ThisSidesStarsArePushedAsideOnlyNextToTheBall()
        {
            const double l = 5.0;
            double mouth = WormholeOptics.MouthAngle((float)l, (float)Film);
            double Bent(double share) { WormholeOptics.Trace(l, Film, mouth * share, out double end); return end - (System.Math.PI - mouth * share); }
            Assert.Greater(Bent(1.02), 20 * Mathf.Deg2Rad, "at its edge");
            Assert.Less(Bent(2.0), 5 * Mathf.Deg2Rad, "a sharp-edged ball: a narrow ring of bent space");
            Assert.Less(Bent(4.0), 2 * Mathf.Deg2Rad);
        }

        [Test]
        public void FarFromTheMouthSpaceIsFlat()
        {
            WormholeOptics.Trace(400.0, Film, 2.0, out double end);
            Assert.AreEqual(System.Math.PI - 2.0, end, 1e-3);
            Assert.AreEqual(1f / 400f, WormholeOptics.MouthAngle(400f, (float)Film), 1e-4f, "a small ball in the distance");
            Assert.AreEqual(Mathf.PI / 2f, WormholeOptics.MouthAngle(0.2f, 0.35f), 1e-4f, "half of all there is, from the throat");
        }

        [Test]
        public void TheTwoSidesMeetInTheMiddleOfTheThroat()
        {
            // the swap: what was seen ahead through the throat is what is seen ahead coming out of it
            for (double theta = 0.0; theta < 1.5; theta += 0.1)
            {
                Assert.IsTrue(WormholeOptics.Trace(0.0, 8.0, theta, out double ahead));
                Assert.IsFalse(WormholeOptics.Trace(0.0, 8.0, System.Math.PI - theta, out double outward));
                Assert.AreEqual(ahead, outward, 1e-6, $"theta {theta:F1}");
            }
        }

        [Test]
        public void InThePassageTheFarSideIsABallAheadWithRingsOfItRoundIt()
        {
            // a long throat winds the far sky up: straight on it is as it is, and looking further off the way the ray has gone
            // round the throat once more by each ring (the paper's fig. 13; the walls of the film's passage)
            const double a = 8.0;
            Assert.IsTrue(WormholeOptics.Trace(0.0, a, 0.0, out double ahead));
            Assert.AreEqual(0.0, ahead, 1e-9);
            Assert.IsTrue(WormholeOptics.Trace(0.0, a, 0.3, out double first));
            Assert.Less(first, System.Math.PI, "the ball ahead: the first picture of it");
            Assert.IsTrue(WormholeOptics.Trace(0.0, a, 1.0, out double wall));
            Assert.Greater(wall, 4 * System.Math.PI, "rings");
            // ... and they come at the ship as it flies: the same ray has less of the throat left to wind round
            Assert.IsTrue(WormholeOptics.Trace(-4.0, a, 1.0, out double later));
            Assert.AreEqual(wall - 4.0 * System.Math.Tan(1.0), later, 1e-6);
        }

        [Test]
        public void TheTableCoversTheMouthThenTheRest()
        {
            var table = new ushort[WormholeOptics.Width * 2];
            var ends = new double[WormholeOptics.Width];
            WormholeOptics.Fill(3f, (float)Film, table, ends);
            Assert.AreEqual(0f, Mathf.HalfToFloat(table[0]), 1e-3f, "straight through the middle: straight out of the other side");
            Assert.AreEqual(0f, Mathf.HalfToFloat(table[table.Length - 2]), 1e-2f, "straight away from it");
            foreach (var h in table) Assert.IsTrue(!float.IsNaN(Mathf.HalfToFloat(h)) && !float.IsInfinity(Mathf.HalfToFloat(h)));
            double mouth = WormholeOptics.MouthAngle(3f, (float)Film);
            for (int i = 1; i < WormholeOptics.Width; i++)
                Assert.GreaterOrEqual(WormholeOptics.Angle(i, mouth), WormholeOptics.Angle(i - 1, mouth), $"entry {i}");
            // how much of the sky a pixel takes in: twice its own share and more in the ball, a whole turn's worth at the rim, as
            // little as anywhere far from it
            Assert.That(Mathf.HalfToFloat(table[2 * 10 + 1]), Is.InRange(4f, 12f), "in the ball");
            Assert.Greater(Mathf.HalfToFloat(table[2 * (WormholeOptics.Half - 1) + 1]), 1000f, "at the rim");
            Assert.AreEqual(1f, Mathf.HalfToFloat(table[2 * (WormholeOptics.Width - 2) + 1]), 0.05f, "far from it");
            // (the same in a long throat, where the rays wind up without end toward its walls)
            WormholeOptics.Fill(2f, 8f, table, ends);
            foreach (var h in table) Assert.IsTrue(!float.IsNaN(Mathf.HalfToFloat(h)) && !float.IsInfinity(Mathf.HalfToFloat(h)));
        }

        [Test]
        public void TheRideIsAFewSecondsWithNoJumpInIt()
        {
            Assert.That(WormholeTimeline.EnterMs + WormholeTimeline.ExitMs, Is.InRange(3000f, 7000f), "a few seconds");
            const float R = 400f, Half = WormholeTimeline.ThroatRide * R;
            foreach (float from in new[] { 0f, -30f, -600f })
            {
                Assert.AreEqual(from, WormholeTimeline.In(0f, from, 0.3f, Half), 1e-3f, "from where the camera is");
                Assert.AreEqual(Half, WormholeTimeline.In(WormholeTimeline.EnterMs, from, 0.3f, Half), 1e-2f, "to the middle");
                float last = from;
                for (float ms = 16f; ms <= WormholeTimeline.EnterMs; ms += 16f)
                {
                    float way = WormholeTimeline.In(ms, from, 0.3f, Half);
                    Assert.Greater(way, last, $"onward at {ms}");
                    last = way;
                }
            }
            float left = Half;
            Assert.AreEqual(Half, WormholeTimeline.Out(0f, Half, 430f, 0.1f), 1e-2f, "on from the middle");
            for (float ms = 16f; ms <= WormholeTimeline.ExitMs; ms += 16f)
            {
                float way = WormholeTimeline.Out(ms, Half, 430f, 0.1f);
                Assert.Less(way, left, $"onward at {ms}");
                left = way;
            }
            Assert.AreEqual(-430f, WormholeTimeline.Out(WormholeTimeline.ExitMs, Half, 430f, 0.1f), 1e-2f, "the arrival point");
            float before = Half - WormholeTimeline.In(WormholeTimeline.EnterMs - 1f, 0f, 0.3f, Half), after = Half - WormholeTimeline.Out(1f, Half, 430f, 0.1f);
            Assert.AreEqual(before, after, 0.02f, "as fast out of the middle as into it");
        }

        /// <summary>The passage is a tube of the two skies with no mouth at either end (the user, 2026-12-18, of a passage that
        /// was the sky flown into alone, opening out: the film's wormhole "does have that kind of tube. I simply didn't want
        /// a tube to go in by and a tube to come out of, which doesn't mean it isn't to look like a tube; coming out is a
        /// slow withdrawal from the distortion into normal space. And the wormhole doesn't show the other region's colours
        /// directly, or there could be no background of sky boxes changing gradually"): the ball's picture goes over into
        /// the tube, its walls are the sky left as they come and go over to the sky ahead slowly, round the middle of the
        /// ride; the tube opens out into that sky, and only then does the arrival come into sight. And (of a ball that
        /// showed the other end's sky, at rest: it "takes the current region's background directly", and its view "has to
        /// be moving as well", so that going in joins on with no seam) the ride begins as the ball has the tube: folded
        /// as it is seen through the ball, its walls running as fast as they ran in it. And (of a tube that opened out
        /// into the sky ahead, the arrival fading into that: "there shouldn't be ripples on water", "the station comes
        /// fading in, of all things: that is still less acceptable") the sky ahead as it is, the arrival in it, comes
        /// up the tube from far down it, after the swap and once the walls are that sky's, ever slower; then what
        /// draws it out goes, with the rest of the tube's shape, and nothing is left to fade in.</summary>
        [Test]
        public void ThePassageIsATubeOfTheTwoSkiesWithNoMouthAtEitherEnd()
        {
            float whole = WormholeTimeline.EnterMs + WormholeTimeline.ExitMs;
            var before = WormholeTimeline.Passage(0f);
            Assert.AreEqual(0f, before.shown, 1e-6f, "nothing of it over the ball as the ship is taken");
            Assert.AreEqual(WormholeTimeline.FoldSeen, before.seen, 1e-6f, "the tube as the ball shows it");
            Assert.AreEqual(WormholeTimeline.RestRate, before.runRate, 1e-4f, "its walls run on as they ran in the ball");
            Assert.AreEqual(0f, before.mix + before.run + before.plain + before.arrival + before.light + before.ahead, 1e-6f);
            Assert.AreEqual(1f, before.tube, 1e-6f);
            Assert.AreEqual(2f, before.bent + before.lost, 1e-6f, "the tube as the ball has it: its bends, its dark");
            Assert.AreEqual(WormholeTimeline.AheadFar, before.near, 1e-6f, "the sky ahead far down the tube");
            Assert.AreEqual(WormholeTimeline.Stretch, before.stretch, 1e-5f);
            Assert.AreEqual(1f, before.lit, 1e-6f, "the hull as its region lights it");
            Assert.Greater(before.seen - WormholeTimeline.Passage(16f).seen, 0.005f, "the ball's picture opens on as it did while the ball grew");
            for (float ms = 16f; ms <= whole; ms += 16f)
            {
                var p = WormholeTimeline.Passage(ms);
                Assert.GreaterOrEqual(p.shown, before.shown);
                Assert.LessOrEqual(p.seen, before.seen, $"the ball's picture of the tube only ever opens out, at {ms}");
                Assert.LessOrEqual(p.tube, before.tube, $"the tube's shape only ever goes, at {ms}");
                Assert.LessOrEqual(p.bent, before.bent);
                Assert.LessOrEqual(p.lost, before.lost);
                if (p.tube < 0.5f) Assert.AreEqual(0f, p.bent + p.lost, 1e-6f, $"a straight tube with no dark in it well before space is as it is, at {ms}");
                if (p.lost < 0.5f) Assert.AreEqual(0f, p.bent, 1e-6f, $"the tube is straight before its dark has drawn back from what lies straight ahead, at {ms}");
                Assert.GreaterOrEqual(p.mix, before.mix, $"the sky ahead only ever comes, at {ms}");
                Assert.Greater(p.run, before.run, $"the walls run one way, at {ms}");
                Assert.GreaterOrEqual(p.plain, before.plain);
                Assert.GreaterOrEqual(p.arrival, before.arrival);
                Assert.GreaterOrEqual(p.light, before.light);
                Assert.That(p.lit, Is.InRange(0f, 1f));
                Assert.GreaterOrEqual(p.ahead, before.ahead, $"the sky ahead as it is only ever comes, at {ms}");
                Assert.LessOrEqual(p.near, before.near, $"up the tube, at {ms}");
                Assert.LessOrEqual(p.stretch, before.stretch, $"and is only ever drawn out less, at {ms}");
                Assert.That(p.stretch, Is.InRange(1f, WormholeTimeline.Stretch + 1e-4f));
                // (the trails the stars have are the way the walls and that sky really go meanwhile)
                Assert.AreEqual((p.run - before.run) / 0.016f, 0.5f * (before.runRate + p.runRate), 0.01f, $"the walls' trails are their own pace at {ms}");
                if (p.ahead > 0f && before.ahead > 0f)
                {
                    Assert.AreEqual((before.near - p.near) / 0.016f, 0.5f * (before.nearRate + p.nearRate), 0.03f, $"the sky ahead's trails are its own pace at {ms}");
                    Assert.LessOrEqual(p.nearRate, before.nearRate, $"it comes ever slower, at {ms}");
                }
                if (ms <= 1000f) Assert.AreEqual(0f, p.mix, 1e-6f, $"the walls are the sky left as they come: nothing of the other region's at once, at {ms}");
                if (p.near < 0.5f * WormholeTimeline.AheadFar) Assert.AreEqual(1f, p.mix, 1e-6f, $"the walls are the sky ahead before that sky as it is is near, at {ms}");
                if (p.tube < 1f) Assert.Less(p.near, 1.5f, $"that sky is all but round the ship before it is drawn out less, at {ms}");
                if (p.arrival > 0f) Assert.Less(p.tube, 0.05f, $"what is see-through comes back in a space all but as it is, at {ms}");
                if (ms <= WormholeTimeline.EnterMs)
                {
                    Assert.AreEqual(3f, p.tube + p.bent + p.lost, 1e-6f, $"a tube until past the swap, at {ms}");
                    Assert.AreEqual(0f, p.arrival + p.ahead, 1e-6f, $"the screen has the region left until the swap, at {ms}");
                    Assert.LessOrEqual(p.lit, before.lit, $"the sky left goes from the hull at {ms}");
                }
                else if (ms - 16f >= WormholeTimeline.EnterMs) Assert.GreaterOrEqual(p.lit, before.lit, $"the sky ahead comes on the hull at {ms}");
                before = p;
            }
            // the swap: all of the picture is the tube, the skies half changed over, the hull has the next region's light and
            // nothing of either sky
            var middle = WormholeTimeline.Passage(WormholeTimeline.EnterMs);
            Assert.AreEqual(1f, middle.shown, 1e-6f);
            Assert.AreEqual(0f, middle.seen, 1e-6f, "the tube round the ship as it is");
            Assert.AreEqual(1f, middle.tube, 1e-6f);
            Assert.That(middle.mix, Is.InRange(0.3f, 0.8f), "the skies change over round the middle of the ride");
            Assert.AreEqual(1f, middle.light, 1e-6f, "the next region's light before its level takes over");
            Assert.AreEqual(0f, middle.lit, 1e-5f, "nothing of either sky on the hull as the region changes");
            Assert.AreEqual(0f, middle.arrival + middle.ahead, 1e-6f);
            // ... and one clock over it
            WormholeTimeline.Look a = WormholeTimeline.Passage(WormholeTimeline.EnterMs - 1f), b = WormholeTimeline.Passage(WormholeTimeline.EnterMs + 1f);
            Assert.AreEqual(a.run, b.run, 0.01f);
            Assert.AreEqual(a.runRate, b.runRate, 0.01f);
            Assert.AreEqual(a.mix, b.mix, 0.01f);
            Assert.AreEqual(a.plain, b.plain, 0.01f);
            Assert.AreEqual(a.light, b.light, 0.01f);
            Assert.AreEqual(a.lit, b.lit, 0.01f);
            // slowly: the skies take a good part of the ride to change over, the tube's shape a second and more to go
            Assert.GreaterOrEqual(WormholeTimeline.MixMs, 0.35f * whole);
            Assert.GreaterOrEqual(WormholeTimeline.EaseMs, 1500f);
            var end = WormholeTimeline.Passage(whole);
            Assert.AreEqual(0f, end.tube + end.bent + end.lost, 1e-6f, "no tube left");
            Assert.AreEqual(1f, end.stretch, 1e-6f, "space as it is");
            Assert.AreEqual(0f, end.near, 1e-6f, "the sky ahead round the ship");
            Assert.AreEqual(0f, end.nearRate, 1e-4f, "at rest");
            Assert.AreEqual(1f, end.ahead, 1e-6f);
            Assert.AreEqual(1f, end.mix, 1e-6f);
            Assert.AreEqual(1f, end.plain, 1e-6f, "its sky in its own light");
            Assert.AreEqual(1f, end.arrival, 1e-6f, "and what is see-through in it");
            Assert.AreEqual(1f, end.lit, 1e-6f, "its light on the hull");
        }

        /// <summary>By the mouth the level's fog sprites are gone (WormholeView.Dust), whatever else fades them meanwhile.</summary>
        [Test]
        public void TheFogThinsByTheMouthWhateverElseFadesIt()
        {
            var go = new GameObject("fog");
            var material = new Material(Shader.Find("GoF2/SpaceDust"));
            try
            {
                var fog = go.AddComponent<SpaceDust>();
                fog.Build(material, 2, 10000f, 10000f, new Color(0.5f, 0.6f, 0.7f, 0.8f), 10000f, 5000f, 1000f);
                var drawn = go.GetComponent<MeshRenderer>().sharedMaterial;
                float Strength() => drawn.GetColor("_Color").a;
                Assert.AreEqual(0.8f, Strength(), 1e-5f);
                fog.Thin(0.5f);
                Assert.AreEqual(0.4f, Strength(), 1e-5f, "half of it by the mouth");
                fog.Fade(0.5f);
                Assert.AreEqual(0.2f, Strength(), 1e-5f, "and a jump's fade on top of that");
                fog.Fade(1f);
                Assert.AreEqual(0.4f, Strength(), 1e-5f, "the jump over, the mouth's say stands");
                fog.Thin(0f);
                Assert.AreEqual(0f, Strength(), 1e-5f, "none in the passage");
                fog.Thin(1f);
                Assert.AreEqual(0.8f, Strength(), 1e-5f);
                Assert.AreEqual(new Color(0.5f, 0.6f, 0.7f, 0.8f).r, drawn.GetColor("_Color").r, 1e-5f, "its colour is left alone");
                Object.DestroyImmediate(drawn);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(material);
            }
        }
    }
}
