// HyperJumpTimelineTests.cs
// Feature: the seamless planet jump's clock (Data.HyperJumpTimeline, World.HyperJump; Options > Gameplay "Seamless planet
// travel", docs/notes/navigation.md "Seamless planet travel"): at most 8 s, a push and a pull, 30 km on either side.

using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class HyperJumpTimelineTests
    {
        const float Cruise = FlightModel.BaseSpeed;

        [Test]
        public void TheWholeJumpTakesAtMostEightSeconds()
        {
            Assert.That(HyperJumpTimeline.TotalMs, Is.LessThanOrEqualTo(8000f));
            Assert.That(HyperJumpTimeline.SpoolMs, Is.LessThan(HyperJumpTimeline.SwapMs));
            Assert.That(HyperJumpTimeline.SwapMs, Is.LessThan(HyperJumpTimeline.TotalMs));
        }

        [Test]
        public void TheSpeedClimbsToThePeakAndFallsBackToTheShipsOwn()
        {
            Assert.That(HyperJumpTimeline.Speed(0f, Cruise, Cruise), Is.EqualTo(Cruise), "the ship's own speed while the drive spools");
            Assert.That(HyperJumpTimeline.Speed(HyperJumpTimeline.SpoolMs, Cruise, Cruise), Is.EqualTo(Cruise).Within(1e-4f), "no jump as it starts");
            Assert.That(HyperJumpTimeline.Speed(HyperJumpTimeline.SwapMs, Cruise, Cruise), Is.EqualTo(HyperJumpTimeline.PeakSpeed).Within(1e-3f));
            Assert.That(HyperJumpTimeline.Speed(HyperJumpTimeline.TotalMs, Cruise, 0.3f), Is.EqualTo(0.3f).Within(1e-4f), "the arrival's speed at the stop");
            float last = 0f;
            for (float ms = HyperJumpTimeline.SpoolMs; ms <= HyperJumpTimeline.SwapMs; ms += 50f)
            {
                float v = HyperJumpTimeline.Speed(ms, Cruise, Cruise);
                Assert.That(v, Is.GreaterThanOrEqualTo(last), $"speeding up at {ms} ms");
                last = v;
            }
            last = float.MaxValue;
            for (float ms = HyperJumpTimeline.SwapMs + 1f; ms <= HyperJumpTimeline.TotalMs; ms += 50f)
            {
                float v = HyperJumpTimeline.Speed(ms, Cruise, Cruise);
                Assert.That(v, Is.LessThanOrEqualTo(last), $"slowing down at {ms} ms");
                last = v;
            }
        }

        [Test]
        public void TheAccelerationIsFeltLateAndTheBrakingEarly()
        {
            // The push: half the acceleration's time gets an eighth of the climb; the pull: half the braking's time sheds
            // seven eighths of the speed.
            float half = HyperJumpTimeline.SpoolMs + HyperJumpTimeline.AccelerateMs / 2f;
            Assert.That(HyperJumpTimeline.Speed(half, 0f, 0f), Is.EqualTo(HyperJumpTimeline.PeakSpeed / 8f).Within(1e-2f));
            float braked = HyperJumpTimeline.SwapMs + HyperJumpTimeline.DecelerateMs / 2f;
            Assert.That(HyperJumpTimeline.Speed(braked, 0f, 0f), Is.EqualTo(HyperJumpTimeline.PeakSpeed / 8f).Within(1e-2f));
        }

        [Test]
        public void TheDistanceFlownMatchesTheSpeed()
        {
            foreach (float cruise in new[] { 0f, Cruise, 1.2f })
            {
                float sum = 0f, step = 1f;
                for (float ms = 0f; ms < HyperJumpTimeline.SwapMs; ms += step) sum += HyperJumpTimeline.Speed(ms + step / 2f, cruise, cruise) * step;
                Assert.That(HyperJumpTimeline.Departed(HyperJumpTimeline.SwapMs, cruise), Is.EqualTo(sum).Within(sum * 0.002f), $"cruise {cruise}");
            }
            foreach (float arrival in new[] { 0f, Cruise, 1.2f })
            {
                float sum = 0f, step = 1f;
                for (float ms = HyperJumpTimeline.SwapMs; ms < HyperJumpTimeline.TotalMs; ms += step) sum += HyperJumpTimeline.Speed(ms + step / 2f, arrival, arrival) * step;
                Assert.That(HyperJumpTimeline.ArrivalWay(arrival), Is.EqualTo(sum).Within(sum * 0.002f), $"arrival {arrival}");
                Assert.That(HyperJumpTimeline.Remaining(HyperJumpTimeline.SwapMs, arrival), Is.EqualTo(HyperJumpTimeline.ArrivalWay(arrival)).Within(1f));
                Assert.That(HyperJumpTimeline.Remaining(HyperJumpTimeline.TotalMs, arrival), Is.EqualTo(0f).Within(1e-3f), "stopped at the arrival point");
            }
        }

        [Test]
        public void TheOrbitLeftIsThirtyKilometresBehindBeforeTheSwap()
        {
            // 30 km on the HUD = 480 000 units (Navigation.FormatDistance: units / 16 metres); even from a standstill.
            Assert.That(HyperJumpTimeline.ClearUnits, Is.EqualTo(30000f * 16f));
            Assert.That(HyperJumpTimeline.Departed(HyperJumpTimeline.SwapMs, 0f), Is.GreaterThan(HyperJumpTimeline.ClearUnits));
        }

        [Test]
        public void TheNextOrbitsShipsComeOnTheRadarWellBeforeTheStop()
        {
            Assert.That(HyperJumpTimeline.Remaining(HyperJumpTimeline.SwapMs, Cruise), Is.GreaterThan(HyperJumpTimeline.RevealUnits), "the arrival starts beyond 30 km");
            float within = -1f;
            for (float ms = HyperJumpTimeline.SwapMs; ms <= HyperJumpTimeline.TotalMs; ms += 10f)
                if (HyperJumpTimeline.Remaining(ms, Cruise) <= HyperJumpTimeline.RevealUnits) { within = ms; break; }
            Assert.That(within, Is.GreaterThan(0f));
            Assert.That(HyperJumpTimeline.TotalMs - within, Is.GreaterThanOrEqualTo(1000f), "a second or more to see them come in");
        }

        [Test]
        public void TheWarpPeaksAtTheSwapAndClearsAtBothEnds_WithNoFlash()
        {
            Assert.That(HyperJumpTimeline.Warp(0f), Is.Zero);
            Assert.That(HyperJumpTimeline.Warp(HyperJumpTimeline.SwapMs), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(HyperJumpTimeline.Warp(HyperJumpTimeline.TotalMs), Is.Zero);
            Assert.That(HyperJumpTimeline.FovAdd(0f), Is.Zero);
            Assert.That(HyperJumpTimeline.FovAdd(HyperJumpTimeline.SwapMs), Is.GreaterThan(20f), "flung wide at the peak");
            Assert.That(HyperJumpTimeline.FovAdd(HyperJumpTimeline.TotalMs), Is.Zero);
            Assert.That(HyperJumpTimeline.CameraPush(HyperJumpTimeline.SwapMs - 1f), Is.LessThan(0f), "pressed back while accelerating");
            Assert.That(HyperJumpTimeline.CameraPush(HyperJumpTimeline.SwapMs + 0.35f * HyperJumpTimeline.DecelerateMs), Is.GreaterThan(2f), "thrown forward while braking");
            Assert.That(HyperJumpTimeline.CameraPush(HyperJumpTimeline.TotalMs), Is.Zero);
            Assert.That(HyperJumpTimeline.SkyBlend(HyperJumpTimeline.SpoolMs), Is.Zero);
            Assert.That(HyperJumpTimeline.SkyBlend(HyperJumpTimeline.SwapMs), Is.EqualTo(1f).Within(1e-4f), "the next orbit's sky whole at the swap");
        }

        // The user (2026-12-13): the stretched picture snapped back to normal at the swap (the camera's push jumped from 7 m back
        // to 5.5 m ahead there, the warp and the view's width turned from rising to falling at once). The look crests there.
        [Test]
        public void TheLookCrestsAtTheSwapWithoutAJolt()
        {
            System.Func<float, float>[] curves = { HyperJumpTimeline.Warp, HyperJumpTimeline.FovAdd, HyperJumpTimeline.CameraPush };
            float[] range = { 1f, 36f, 11f };
            const float swap = HyperJumpTimeline.SwapMs;
            for (int i = 0; i < curves.Length; i++)
            {
                var f = curves[i];
                Assert.That(System.Math.Abs(f(swap + 1f) - f(swap - 1f)), Is.LessThan(range[i] * 1e-3f), $"curve {i}: no jump at the swap");
                // hardly moving round the swap (a crest), and never faster than a smooth turn anywhere
                Assert.That(System.Math.Abs(f(swap + 60f) - f(swap - 60f)), Is.LessThan(range[i] * 0.02f), $"curve {i}: level at the swap");
                for (float ms = 20f; ms < HyperJumpTimeline.TotalMs; ms += 20f)
                    Assert.That(System.Math.Abs(f(ms) - f(ms - 20f)), Is.LessThan(range[i] * 0.03f), $"curve {i} at {ms} ms");
            }
        }

        [Test]
        public void ThePlanetFlownAtGrowsFromItsSizeHereToItsOwnWithoutAJumpAtTheSwap()
        {
            const float start = 0.08f;
            float total = HyperJumpTimeline.TotalWay(Cruise, Cruise);
            float growth = HyperJumpTimeline.GrowthUnits(start, total);
            float WayAt(float ms)
            {
                float departed = HyperJumpTimeline.Departed(ms, Cruise);
                return HyperJumpTimeline.WayLeft(ms, departed, Cruise, Cruise);
            }
            Assert.That(WayAt(0f), Is.EqualTo(total).Within(total * 1e-4f), "the whole way ahead at the start");
            Assert.That(HyperJumpTimeline.PlanetSize(WayAt(0f), growth), Is.EqualTo(start).Within(1e-3f), "the size it has in the orbit left");
            Assert.That(HyperJumpTimeline.PlanetSize(WayAt(HyperJumpTimeline.TotalMs), growth), Is.EqualTo(1f).Within(1e-4f), "its own size at the stop");
            float before = HyperJumpTimeline.PlanetSize(WayAt(HyperJumpTimeline.SwapMs - 0.01f), growth);
            float after = HyperJumpTimeline.PlanetSize(WayAt(HyperJumpTimeline.SwapMs + 0.01f), growth);
            Assert.That(after, Is.EqualTo(before).Within(1e-3f), "the swap changes nothing on the screen");
            float last = 0f;
            for (float ms = 0f; ms <= HyperJumpTimeline.TotalMs; ms += 25f)
            {
                float size = HyperJumpTimeline.PlanetSize(WayAt(ms), growth);
                Assert.That(size, Is.GreaterThanOrEqualTo(last - 1e-5f), $"growing at {ms} ms");
                last = size;
            }
        }

        [Test]
        public void TheOrbitLeftShrinksBehind()
        {
            Assert.That(HyperJumpTimeline.LeaveSize(0f), Is.EqualTo(1f));
            Assert.That(HyperJumpTimeline.LeaveSize(HyperJumpTimeline.LeaveUnits), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(HyperJumpTimeline.LeaveSize(HyperJumpTimeline.Departed(HyperJumpTimeline.SwapMs, Cruise)), Is.LessThan(0.3f));
            Assert.That(HyperJumpTimeline.HandOver(HyperJumpTimeline.SpoolMs - 300f), Is.Zero, "the orbit left's sky stays while the drive spools");
            Assert.That(HyperJumpTimeline.HandOver(HyperJumpTimeline.SpoolMs + 700f), Is.EqualTo(1f), "the next one's planets have it early in the run");
            Assert.That(HyperJumpTimeline.LightTurn(HyperJumpTimeline.SwapMs), Is.EqualTo(1f), "the next orbit's lights by the swap");
        }
    }
}
