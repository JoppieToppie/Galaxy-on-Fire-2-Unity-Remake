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
            target.Observe("Lady Ashe", true, ulong.MaxValue, false);
            Assert.IsTrue(target.IsAlive("Lady Ashe"), "the arrival/cinematic state is still flying");
        }

        [Test]
        public void DestroyingANamedTargetByAPlayerPaysOnce()
        {
            var target = new EventNamedTargetTracker();
            target.Observe("Lady Ashe", true, ulong.MaxValue, false);
            target.Observe("Lady Ashe", false, 7, true);
            Assert.IsFalse(target.IsAlive("Lady Ashe"));
            target.Observe("Lady Ashe", false, 7, true);
            Assert.IsFalse(target.IsAlive("Lady Ashe"), "the target stays destroyed and cannot pay again");
        }

        [Test]
        public void AHiddenOrAbsentTargetStaysAlive()
        {
            var target = new EventNamedTargetTracker();
            target.Observe("Lady Ashe", true, ulong.MaxValue, false);
            target.Observe("Lady Ashe", false, ulong.MaxValue, false);   // hidden for a cutscene, or unloading
            Assert.IsTrue(target.IsAlive("Lady Ashe"), "a cutscene or orbit change is not a kill");
        }

        [Test]
        public void AnNpcKillStillCompletesTheTargetSoTheMissionCanFinish()
        {
            var target = new EventNamedTargetTracker();
            target.Observe("Lady Ashe", true, ulong.MaxValue, false);
            target.Observe("Lady Ashe", false, ulong.MaxValue, true);
            Assert.IsFalse(target.IsAlive("Lady Ashe"), "else the mission could never finish");
            Assert.IsFalse(target.PlayerDestroyed("Lady Ashe"));
        }

        [Test]
        public void AllNamedTargetsCompleteOnlyAfterTheLastPlayerKill()
        {
            var target = new EventNamedTargetTracker();
            string[] aces = { "Silver Fox", "Gravedigger", "Lady Ashe" };
            target.Observe(aces[0], false, 1, true);
            target.Observe(aces[1], false, 1, true);
            Assert.IsFalse(target.AllDestroyed(aces));
            target.Observe(aces[2], false, 1, true);
            Assert.IsTrue(target.AllDestroyed(aces));
        }

        [Test]
        public void NumberedNamedGroupCountsLivingMembers()
        {
            var target = new EventNamedTargetTracker();
            target.Observe("Blue Wing 1", true, ulong.MaxValue, false);
            target.Observe("Blue Wing 2", true, ulong.MaxValue, false);
            target.Observe("Blue Wing 1", false, ulong.MaxValue, true);
            Assert.AreEqual(1, target.MatchingAlive("Blue Wing"));
        }

        [Test]
        public void AnNpcKillEndsTheTargetButIsntThePlayers()
        {
            var target = new EventNamedTargetTracker();
            target.Observe("Silver Fox", true, ulong.MaxValue, false);
            target.Observe("Silver Fox", false, ulong.MaxValue, true);   // an NPC's kill
            Assert.AreEqual(0, target.MatchingAlive("Silver Fox"));
            Assert.AreEqual(0, target.MatchingPlayerDestroyed("Silver Fox"));
            target.Observe("Blue Wing 1", false, 0UL, true);                // the player's
            Assert.AreEqual(1, target.MatchingPlayerDestroyed("Blue Wing"));
        }

        [Test]
        public void ANewBatchCanHaveALivingSameNamedTarget()
        {
            var dead = new EventNamedTargetTracker();
            var fresh = new EventNamedTargetTracker();
            dead.Observe("Ace", false, ulong.MaxValue, true);
            fresh.Observe("Ace", true, ulong.MaxValue, false);
            Assert.AreEqual(0, dead.MatchingAlive("Ace"));
            Assert.AreEqual(1, fresh.MatchingAlive("Ace"));
        }
    }
}
