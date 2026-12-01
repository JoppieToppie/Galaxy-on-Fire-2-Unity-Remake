// RandomEventsTests.cs
// Feature: CLAUDE.md "Random events" (docs/notes/random-events.md): the Random events rule (renamed from the pirate
// events' rule, its old save name read as the new one), the catalogue, where an event may happen (RandomEvents.Allowed /
// Fits), an event seen coming back on the next visit, and every kind's ships (TrafficPlan.AddRandomEventShips): all
// carrying the event's id, the ones to fight neutral to the player until it joins, more of them with more pilots.
// Expected values: the user's decisions 2026-12-01 (one orbit entry in 50, opt-in: nothing targets the player before
// joining); where only the code defines a number (the ship counts) the tests check relations instead.

using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using GoF2Remake.Multiplayer;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class RandomEventsTests : NpcTestBase
    {
        [Test]
        public void TheOldRuleNameLoadsAsTheNewOne()
        {
            Assert.AreEqual(RuleSet.Parse("crew,randomEvents"), SavedGameRules.Renamed(RuleSet.Parse("crew,pirateEvents")));
            Assert.AreEqual(RuleSet.Parse("crew"), SavedGameRules.Renamed(RuleSet.Parse("crew")));
            Assert.AreEqual("randomevents", SessionRules.RandomEvents);
        }

        [Test]
        public void OneOrbitEntryInFifty() => Assert.AreEqual(50, RandomEvents.Chance);

        [Test]
        public void TheCatalogue()
        {
            var keys = RandomEvents.All.Select(k => k.key).ToList();
            CollectionAssert.AllItemsAreUnique(keys);
            for (int i = 0; i < RandomEvents.All.Length; i++)
            {
                var k = RandomEvents.All[i];
                Assert.AreEqual(i + 1, k.id, k.key);
                Assert.AreSame(k, RandomEvents.Get(k.id));
                Assert.AreSame(k, RandomEvents.Get(k.key));
                Assert.IsFalse(string.IsNullOrEmpty(k.title) || string.IsNullOrEmpty(k.call) || string.IsNullOrEmpty(k.won), k.key);
                Assert.Greater(RandomEvents.Pay(k, 10), 0, k.key);
            }
            Assert.IsNull(RandomEvents.Get(0));
            Assert.IsNull(RandomEvents.Get(RandomEvents.All.Length + 1));
        }

        [Test]
        public void ModsCanOverrideAddDisableAndRestoreScenarios()
        {
            var catalog = RandomEvents.BuiltIn.ToDictionary(k => k.key);
            var warnings = new List<string>();
            try
            {
                ModRandomEvents.ApplyFile(null, catalog, """
                    [
                      {"key":"convoy","remove":true},
                      {"key":"armada","orbit":false},
                      {"key":"test_convoy","template":"convoy","title":"Custom convoy"},
                      {"key":"test_patrol","worldEvent":true,"ships":[{"side":"hostile","count":3},{"side":"protect","freighter":true}]}
                    ]
                    """, warnings.Add);
                RandomEvents.ReplaceCatalog(catalog.Values);
                Assert.IsEmpty(warnings);
                Assert.IsNull(RandomEvents.Get("convoy"));
                Assert.IsFalse(RandomEvents.Get("armada").orbit);
                Assert.AreEqual("convoy", RandomEvents.Get("test_convoy").template);
                var custom = RandomEvents.Get("test_patrol");
                Assert.AreSame(custom, RandomEvents.Get(custom.id));

                var ships = new List<SpawnSpec>();
                TrafficPlan.AddRandomEventShips(null, ships, custom.id, 20, 0, Vector3.zero);
                Assert.AreEqual(3, ships.Count(s => s.eventSide == RandomEvents.Hostile && s.alwaysNeutral));
                Assert.AreEqual(1, ships.Count(s => s.eventSide == RandomEvents.Protect && s.freighter));
                Assert.IsTrue(ships.All(s => s.randomEvent == custom.id));

                ModRandomEvents.ApplyFile(null, catalog, """[{"key":"convoy","enabled":true},{"key":"test_patrol","enabled":false}]""", warnings.Add);
                RandomEvents.ReplaceCatalog(catalog.Values.Reverse());
                Assert.IsEmpty(warnings);
                Assert.AreEqual(5, RandomEvents.Get("convoy").id);
                Assert.IsNull(RandomEvents.Get(custom.id));
            }
            finally { RandomEvents.ReplaceCatalog(RandomEvents.BuiltIn); }
        }

        [Test]
        public void ScheduledRandomEventsRequireTheSessionRuleAndAnEnabledScenario()
        {
            var before = NetRules.Host;
            try
            {
                var world = new WorldEventDef { key = "test", kind = "random", scenario = "convoy" };
                NetRules.Host = RuleSet.Empty;
                Assert.IsFalse(WorldDefs.CanRun(world));
                NetRules.Host = RuleSet.Of(SessionRules.RandomEvents);
                Assert.IsTrue(WorldDefs.CanRun(world));
                world.scenario = "armada";
                Assert.IsFalse(WorldDefs.CanRun(world));
                NetRules.Host = NetRules.Host.With(SessionRules.CapitalShips, true);
                Assert.IsTrue(WorldDefs.CanRun(world));
                world.scenario = "missing";
                Assert.IsFalse(WorldDefs.CanRun(world));
            }
            finally { NetRules.Host = before; }
        }

        [Test]
        public void WhereTheyMayHappen()
        {
            InFreePlay(5);
            var eanya = SystemOf(20);
            Assert.IsFalse(RandomEvents.Allowed(20, eanya), "the rule off");
            Settings.RandomEvents = true;
            Assert.IsTrue(RandomEvents.Allowed(20, eanya));
            Assert.IsFalse(RandomEvents.Allowed(10, SystemOf(10)), "Thynome, a special orbit");
            SetRank(1);
            Assert.IsFalse(RandomEvents.Allowed(20, eanya), "below rank 2");
        }

        [Test]
        public void TheKindsFitTheirSystems()
        {
            InCompletedWorld(10);
            var armada = RandomEvents.Get("armada");
            var system = SystemOf(20);
            Assert.IsFalse(RandomEvents.Fits(armada, system, 0), "a capital ship event needs the capital ship rule");
            Settings.CapitalShips = true;
            Assert.IsTrue(RandomEvents.Fits(armada, system, 0));
            Assert.IsFalse(RandomEvents.Fits(armada, system, 1), "the armada hits Terran systems");
            Assert.IsTrue(RandomEvents.Fits(RandomEvents.Get("hunt"), system, 1));
            Assert.IsFalse(RandomEvents.Fits(RandomEvents.Get("hunt"), system, 0));
        }

        [Test]
        public void AnEventSeenComesBack()
        {
            InFreePlay(5);
            Settings.RandomEvents = true;
            RandomEvents.Rolls = true;
            var system = SystemOf(20);
            RandomEvents.Seen(20, system.index, 5);
            Assert.AreEqual(5, RandomEvents.Roll(20, system, system.raceId)?.id);
            Assert.IsNotNull(RandomEvents.InSystem(system.index));
            StringAssert.Contains("⚔", RandomEvents.InfoLine(system.index));
            RandomEvents.Done(20);
            Assert.IsNull(RandomEvents.KnownAt(20));
            Assert.AreEqual("", RandomEvents.InfoLine(system.index));
        }

        [Test]
        public void NoRollWhileTheTrafficTestsRun()
        {
            InFreePlay(5);
            Settings.RandomEvents = true;
            for (int i = 0; i < 50; i++) Assert.IsFalse(Build(20).Any(s => s.randomEvent != 0));
        }

        static List<SpawnSpec> Ships(int id, int pilots = 1)
        {
            var list = new List<SpawnSpec>();
            TrafficPlan.AddRandomEventShips(Db, list, id, 20, 0, new Vector3(0f, 0f, 130000f), pilots);
            return list;
        }

        static bool Fights(SpawnSpec s) => s.eventSide == RandomEvents.Hostile || s.eventSide == RandomEvents.Boss;

        [Test]
        public void EveryKindBuildsItsShips()
        {
            InCompletedWorld(10);
            Settings.CapitalShips = true;
            foreach (var k in RandomEvents.All)
            {
                Random.InitState(k.id);
                var list = Ships(k.id);
                Assert.IsNotEmpty(list, k.key);
                Assert.IsTrue(list.All(s => s.randomEvent == k.id), k.key + ": every ship carries the event");
                foreach (var s in list.Where(Fights))
                    Assert.IsTrue(s.alwaysNeutral && !s.alwaysEnemy, k.key + ": neutral until the player joins");
                if (k.key == "ghost") { Assert.AreEqual(1, list.Count(s => s.eventSide == RandomEvents.Trigger)); continue; }
                Assert.IsTrue(list.Any(Fights), k.key + ": something to fight");
                Assert.IsFalse(list.Any(s => !Fights(s) && s.alwaysNeutral), k.key + ": only its hostiles are neutral");
            }
        }

        [Test]
        public void MorePilotsBringMoreRaiders()
        {
            InCompletedWorld(10);
            Random.InitState(3);
            int one = Ships(RandomEvents.Get("convoy").id, 1).Count(Fights);
            Random.InitState(3);
            int three = Ships(RandomEvents.Get("convoy").id, 3).Count(Fights);
            Assert.Greater(three, one);
        }

        [Test]
        public void TheProtectedShipsAndTheBoss()
        {
            InCompletedWorld(10);
            Settings.CapitalShips = true;
            Assert.AreEqual(1, Ships(RandomEvents.Get("armada").id).Count(s => s.eventSide == RandomEvents.Boss), "the pirate carrier");
            Assert.AreEqual(1, Ships(RandomEvents.Get("armada").id).Count(s => s.eventSide == RandomEvents.Protect), "the battleship");
            Assert.GreaterOrEqual(Ships(RandomEvents.Get("convoy").id).Count(s => s.eventSide == RandomEvents.Protect), 3);
            var hunt = Ships(RandomEvents.Get("hunt").id);
            Assert.AreEqual(41, hunt.Single(s => s.eventSide == RandomEvents.Boss).ship, "the stolen K'Suukk");
        }
    }
}
