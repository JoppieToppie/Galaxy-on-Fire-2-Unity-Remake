using GoF2Remake.Events;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ReviewFixes13EventTests
    {
        [Test]
        public void ArrivalAndCinematicDoNotDestroyANamedTarget()
        {
            var target = new EventNamedTargetTracker();
            Assert.IsTrue(target.IsAlive("Lady Ashe"), "an unobserved target is not a kill");
            target.Observe("Lady Ashe", true, ulong.MaxValue);
            Assert.IsTrue(target.IsAlive("Lady Ashe"), "the arrival/cinematic state is still flying");
        }

        [Test]
        public void DestroyingANamedTargetByAPlayerPaysOnce()
        {
            var target = new EventNamedTargetTracker();
            target.Observe("Lady Ashe", true, ulong.MaxValue);
            target.Observe("Lady Ashe", false, 7);
            Assert.IsFalse(target.IsAlive("Lady Ashe"));
            target.Observe("Lady Ashe", false, 7);
            Assert.IsFalse(target.IsAlive("Lady Ashe"), "the target stays destroyed and cannot pay again");
        }

        [Test]
        public void AnNpcDeathDoesNotCompleteTheBountyTarget()
        {
            var target = new EventNamedTargetTracker();
            target.Observe("Lady Ashe", true, ulong.MaxValue);
            target.Observe("Lady Ashe", false, ulong.MaxValue);
            Assert.IsTrue(target.IsAlive("Lady Ashe"), "NPC or cinematic removal cannot pay the player");
        }

        [Test]
        public void AllNamedTargetsCompleteOnlyAfterTheLastPlayerKill()
        {
            var target = new EventNamedTargetTracker();
            string[] aces = { "Silver Fox", "Gravedigger", "Lady Ashe" };
            target.Observe(aces[0], false, 1);
            target.Observe(aces[1], false, 1);
            Assert.IsFalse(target.AllDestroyed(aces));
            target.Observe(aces[2], false, 1);
            Assert.IsTrue(target.AllDestroyed(aces));
        }
    }
}
