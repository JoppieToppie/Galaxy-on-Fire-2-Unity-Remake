using NUnit.Framework;
using GoF2Remake.Flight;

namespace GoF2Remake.Tests
{
    public class TrafficPopulationTests
    {
        [TestCase(7, 1f, 7)]
        [TestCase(7, 0f, 0)]
        [TestCase(5, 2f, 10)]
        [TestCase(5, 4f, 20)]
        [TestCase(5, 10f, 20)]
        [TestCase(0, 2f, 0)]
        public void ScaleAmbientCount_UsesConfiguredMultiplier(int count, float multiplier, int expected)
        {
            Assert.AreEqual(expected, TrafficPlan.ScaleAmbientCount(count, multiplier));
        }

        [Test]
        public void ScaleAmbientCount_FractionalValuesUseStochasticRounding()
        {
            var saved = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(17);
                int up = 0;
                for (int i = 0; i < 100; i++)
                {
                    int n = TrafficPlan.ScaleAmbientCount(7, 0.5f);
                    Assert.That(n, Is.InRange(3, 4));
                    if (n == 4) up++;
                }
                Assert.That(up, Is.InRange(1, 99));
            }
            finally { UnityEngine.Random.state = saved; }
        }

        [Test]
        public void ScaleAmbientCount_OnePreservesTheOriginalCount()
        {
            Assert.AreEqual(7, TrafficPlan.ScaleAmbientCount(7, 1f));
        } 
        [Test]
        public void ScaleAmbientCount_NeverAddsShipsBelowNormalPopulation()
        {
            for (int populationStep = 0; populationStep <= 10; populationStep++)
            {
                float population = populationStep / 10f;
                for (int i = 0; i < 100; i++)
                    Assert.That(TrafficPlan.ScaleAmbientCount(7, population), Is.InRange(0, 7),
                        "population " + population);
            }
        }

        [Test]
        public void ScaleAmbientCount_ZeroAlwaysRemainsZero()
        {
            for (int i = 0; i < 100; i++)
                Assert.AreEqual(0, TrafficPlan.ScaleAmbientCount(4, 0f));
        }

    }
}
