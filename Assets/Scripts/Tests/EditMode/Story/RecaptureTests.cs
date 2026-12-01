// RecaptureTests.cs
// Feature: CLAUDE.md "Recapture missions" (docs/notes/bar-and-freelance.md; a Discord suggestion, 2026-12). Expected
// behaviour from the suggestion and the brief: offered with the Capital ships rule, single player, from campaign 0x20; the
// Terran battleship first, the carrier past step 0x67 at level 6+, the Vossk battleship past 0x8c at level 12+; about
// 60 000 credits (x1.25 carrier, x1.5 Vossk) + the level's 10 x level^3 like every freelance reward; won when every turret
// is down with the hull standing, failed when the hull dies or the orbit is left first (no travel block, the next docking
// tells it). The orbit: TrafficPlan.AddHijackedCapitalShip, everything pirates and always enemy (one race: no infighting).

using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class RecaptureTests : StoryAreaTestBase
    {
        bool savedCapitalShips;

        [SetUp] public void SaveRule() => savedCapitalShips = Settings.CapitalShips;
        [TearDown] public void RestoreRule() { if (Settings.CapitalShips != savedCapitalShips) Settings.CapitalShips = savedCapitalShips; }

        [Test]
        public void KindsAreTheSpaceLayersCapitalNumbers()
        {
            Assert.AreEqual(SpawnSpec.CapitalBattleship, Recapture.Battleship);
            Assert.AreEqual(SpawnSpec.CapitalCarrier, Recapture.Carrier);
            Assert.AreEqual(SpawnSpec.CapitalVossk, Recapture.Vossk);
        }

        [Test]
        public void OfferedWithTheRuleInSinglePlayerFromTheBigBattlesStep()
        {
            Assert.IsTrue(Recapture.Offered(true, false, 0x20));
            Assert.IsFalse(Recapture.Offered(false, false, 0x80), "needs the Capital ships rule");
            Assert.IsFalse(Recapture.Offered(true, true, 0x80), "not in a session");
            Assert.IsFalse(Recapture.Offered(true, false, 0x1f), "not before step 0x20");
        }

        [Test]
        public void BattleshipFirstBiggerShipsAtHigherStepsAndLevels()
        {
            for (int r = 0; r < 3; r++)
            {
                int roll = r;
                System.Func<int, int> R = n => System.Math.Min(roll, n - 1);
                Assert.AreEqual(Recapture.Battleship, Recapture.Kind(0x67, 20, R), "carrier needs a step past 0x67");
                Assert.AreEqual(Recapture.Battleship, Recapture.Kind(0x90, 5, R), "carrier needs level 6");
            }
            Assert.AreEqual(Recapture.Carrier, Recapture.Kind(0x68, 6, n => n - 1));
            Assert.AreEqual(Recapture.Carrier, Recapture.Kind(0x8c, 20, n => n - 1), "Vossk needs a step past 0x8c");
            Assert.AreEqual(Recapture.Carrier, Recapture.Kind(0x90, 11, n => n - 1), "Vossk needs level 12");
            Assert.AreEqual(Recapture.Vossk, Recapture.Kind(0x8d, 12, n => n - 1));
            Assert.AreEqual(Recapture.Battleship, Recapture.Kind(0x8d, 12, n => 0), "the battleship stays possible");
        }

        [Test]
        public void RewardIsSixtyThousandScaledByTheShip()
        {
            Assert.AreEqual(60000f, Recapture.Reward(Recapture.Battleship));
            Assert.AreEqual(75000f, Recapture.Reward(Recapture.Carrier));
            Assert.AreEqual(90000f, Recapture.Reward(Recapture.Vossk));
        }

        [Test]
        public void WonOnlyWithEveryTurretDownAndTheHullStanding()
        {
            Assert.AreEqual(Recapture.State.Running, Recapture.Check(3, true, false));
            Assert.AreEqual(Recapture.State.Won, Recapture.Check(0, true, false));
            Assert.AreEqual(Recapture.State.Failed, Recapture.Check(0, false, false), "the hull destroyed: nothing to recapture");
            Assert.AreEqual(Recapture.State.Failed, Recapture.Check(2, true, true), "the orbit left");
        }

        [Test]
        public void TheGeneratorOffersItWithTheRuleOnly()
        {
            SetRankFreePlay(10);
            Session.FreePlay = false;
            Session.Kills -= 0x70;
            Session.CampaignMission = 0x70;
            int level = Session.Rank;
            var agent = new Agent { name = "Test Client", race = 0, station = 55, male = true, portrait = new int[5] };

            Settings.CapitalShips = false;
            for (int seed = 0; seed < 300; seed++)
            {
                AgentGenerator.Rng = new System.Random(seed);
                Assert.AreNotEqual(MissionType.Recapture, AgentGenerator.CreateMission(Db, agent, 55, false).type);
            }

            Settings.CapitalShips = true;
            int found = 0;
            for (int seed = 0; seed < 300; seed++)
            {
                AgentGenerator.Rng = new System.Random(seed);
                var m = AgentGenerator.CreateMission(Db, agent, 55, false);
                if (m.type != MissionType.Recapture) continue;
                found++;
                Assert.That(m.good, Is.EqualTo(Recapture.Battleship).Or.EqualTo(Recapture.Carrier), "no Vossk before step 0x8c");
                Assert.AreEqual(Recapture.Difficulty(m.good), m.difficulty);
                Assert.AreEqual(AgentGenerator.Round50(Recapture.Reward(m.good) + 10 * level * level * level), m.reward);
                Assert.AreEqual(Recapture.Name, m.Name);
            }
            Assert.That(found, Is.InRange(10, 60), "about one in ten");
        }

        [Test]
        public void LeavingTheOrbitFailsItAtTheNextDocking()
        {
            Session.FreelanceMission = new FreelanceMission { type = MissionType.Recapture, target = 55, good = Recapture.Battleship };
            Assert.IsTrue(Freelance.IsMissionOrbit(55));
            Assert.IsFalse(Freelance.BlocksTravel(55), "the player may leave, at the mission's cost");
            Assert.AreEqual(Freelance.DockResult.None, Freelance.CheckDocked(55));

            Freelance.Mission.failed = true;   // FreelanceOrbit.OnDestroy with turrets still up
            Assert.IsFalse(Freelance.IsMissionOrbit(55), "not built again on a return");
            Assert.AreEqual(Freelance.DockResult.Failure, Freelance.CheckDocked(12));
        }

        [Test]
        public void TheOfferNamesTheShipAndTheStation()
        {
            var agent = new Agent { name = "Test Client", race = 0, station = 55, offer = AgentOffer.Mission };
            agent.mission = new FreelanceMission { type = MissionType.Recapture, target = 55, good = Recapture.Carrier, reward = 75000 };
            string text = new LoungeChat(Db, agent, 55, null).MissionText(agent.mission, 764);
            Assert.That(text, Does.Contain(Recapture.ShipName(Recapture.Carrier)));
            Assert.That(text, Does.Contain(Db.Stations.Find(s => s.index == 55).name));
            Assert.That(text, Does.Not.Contain("#S"));
        }

        [Test]
        public void TheHijackedShipItsTurretsAndEscortsAreAllHostilePirates()
        {
            SetRankFreePlay(10);
            foreach (int kind in new[] { Recapture.Battleship, Recapture.Carrier, Recapture.Vossk })
            {
                var list = new System.Collections.Generic.List<SpawnSpec>();
                int first = TrafficPlan.AddHijackedCapitalShip(Db, list, kind, 55);
                var host = list[first];
                Assert.AreEqual(kind, host.capital);
                Assert.IsTrue(host.capitalEnhanced, "the enhancements: turrets worth shooting, a killable hull");
                Assert.IsTrue(list.Skip(first).All(s => s.race == Standing.Pirate && s.alwaysEnemy), "one hostile race: none fires at another");
                Assert.That(list.Count(s => s.group == NpcGroup.Turret), Is.EqualTo(kind == Recapture.Battleship ? 7 : kind == Recapture.Carrier ? 8 : 5));
                var escorts = list.Where(s => s.group == NpcGroup.Escort).ToList();
                Assert.That(escorts.Count, Is.GreaterThan(0));
                Assert.IsTrue(escorts.All(s => s.gunItem == NpcTables.GunItem(Standing.Pirate)));
                Assert.That(host.position.z, Is.GreaterThan(0f), "in front of the station");
            }
        }
    }
}
