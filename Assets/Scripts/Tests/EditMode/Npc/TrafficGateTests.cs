// TrafficGateTests.cs
// Feature: docs/notes/npcs-and-combat.md "Gate traffic" (remake, Discord "Random NPCs using jumpgates"): where ships may come
// and go through the orbit's jumpgate (TrafficPlan.GateTrafficHere), the event shares (GateRoll), which ships may leave
// (MayLeaveByGate) and what a convoy is made of (GateConvoy). Statistical checks use fixed UnityEngine.Random seeds.

using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class TrafficGateTests : NpcTestBase
    {
        RuleSet savedRules;
        [SetUp] public void GateTrafficOn() { savedRules = Session.GameRules; Settings.GateTraffic = true; }   // (part of the remake extras)
        [TearDown] public void RulesBack() => Session.GameRules = savedRules;

        static SystemData TerranSystem() => Db.Systems.First(s => s.raceId == 0 && s.index != 15 && s.index != 25 && s.index != 27 && s.index < 32);

        static List<SpawnSpec> Plain(NpcGroup group) => new List<SpawnSpec> { new SpawnSpec { group = group, race = 0, ship = 1 } };

        [Test]
        public void GateTrafficOnlyWhereTheOrbitHasItsOwnTraffic()
        {
            InFreePlay();
            var sys = TerranSystem();
            int station = Db.Stations.First(s => s.system == sys.index).index;
            Assert.IsTrue(TrafficPlan.GateTrafficHere(station, sys, false, Plain(NpcGroup.Local)));
            Assert.IsTrue(TrafficPlan.GateTrafficHere(station, sys, false, Plain(NpcGroup.Freighter)));
            // A story / mission orbit, or one another player runs: never.
            Assert.IsFalse(TrafficPlan.GateTrafficHere(station, sys, true, Plain(NpcGroup.Local)));
            // Nothing of its own (an empty plan: "traffic": "none", the special empty orbits), raiders only, an event's ships.
            Assert.IsFalse(TrafficPlan.GateTrafficHere(station, sys, false, new List<SpawnSpec>()));
            Assert.IsFalse(TrafficPlan.GateTrafficHere(station, sys, false, Plain(NpcGroup.Raider)));
            var evented = Plain(NpcGroup.Local);
            evented[0].eventTag = 3;
            Assert.IsFalse(TrafficPlan.GateTrafficHere(station, sys, false, evented));
            // The Void's orbit, Loma and the pirate loot orbits.
            Assert.IsFalse(TrafficPlan.GateTrafficHere(Session.VoidOrbit, sys, false, Plain(NpcGroup.Local)));
            foreach (int pirate in new[] { 25, 32, 33 })
            {
                var p = Db.Systems.Find(s => s.index == pirate);
                if (p != null) Assert.IsFalse(TrafficPlan.GateTrafficHere(station, p, false, Plain(NpcGroup.Local)), "system " + pirate);
            }
        }

        [Test]
        public void NoGateTrafficWithTheRuleOff()
        {
            InFreePlay();
            var sys = TerranSystem();
            int station = Db.Stations.First(s => s.system == sys.index).index;
            Assert.IsTrue(TrafficPlan.GateTrafficHere(station, sys, false, Plain(NpcGroup.Local)));
            Session.GameRules -= SavedGameRules.GateTraffic;   // a vanilla game (the remake extras off)
            Assert.IsFalse(Settings.GateTraffic);
            Assert.IsFalse(TrafficPlan.GateTrafficHere(station, sys, false, Plain(NpcGroup.Local)), "no arrival, departure or convoy");
            Session.GameRules = SavedGameRules.RemakeContent;
            Assert.IsTrue(Settings.GateTraffic, "part of the remake extras");
        }

        [Test]
        public void GateTrafficNotInTheSupernovaSystemBeforeItsStep()
        {
            var sn = Db.Systems.Find(s => s.index == 27);
            Assume.That(sn, Is.Not.Null);
            int station = Db.Stations.First(s => s.system == 27).index;
            InStory(0x90);
            Assert.IsFalse(TrafficPlan.GateTrafficHere(station, sn, false, Plain(NpcGroup.Local)));
            InStory(0x9e);
            Assert.IsTrue(TrafficPlan.GateTrafficHere(station, sn, false, Plain(NpcGroup.Local)));
        }

        [Test]
        public void GateRollShares()
        {
            Assert.AreEqual(TrafficPlan.GateEvent.Arrival, TrafficPlan.GateRoll(0f, false));
            Assert.AreEqual(TrafficPlan.GateEvent.Arrival, TrafficPlan.GateRoll(0.399f, false));
            Assert.AreEqual(TrafficPlan.GateEvent.Departure, TrafficPlan.GateRoll(0.4f, false));
            Assert.AreEqual(TrafficPlan.GateEvent.Departure, TrafficPlan.GateRoll(0.749f, false));
            Assert.AreEqual(TrafficPlan.GateEvent.Convoy, TrafficPlan.GateRoll(0.75f, false));
            Assert.AreEqual(TrafficPlan.GateEvent.None, TrafficPlan.GateRoll(0.75f, true), "one convoy at a time");
            Assert.AreEqual(TrafficPlan.GateEvent.None, TrafficPlan.GateRoll(0.9f, false));
        }

        [Test]
        public void OnlyPlainTrafficLeavesByTheGate()
        {
            Assert.IsTrue(TrafficPlan.MayLeaveByGate(new SpawnSpec { group = NpcGroup.Local }));
            Assert.IsTrue(TrafficPlan.MayLeaveByGate(new SpawnSpec { group = NpcGroup.Freighter, freighter = true }));
            Assert.IsTrue(TrafficPlan.MayLeaveByGate(new SpawnSpec { group = NpcGroup.Gate }));
            Assert.IsFalse(TrafficPlan.MayLeaveByGate(new SpawnSpec { group = NpcGroup.Raider }));
            Assert.IsFalse(TrafficPlan.MayLeaveByGate(new SpawnSpec { group = NpcGroup.Jumper }));
            Assert.IsFalse(TrafficPlan.MayLeaveByGate(new SpawnSpec { group = NpcGroup.Local, wantedIndex = 2 }), "a Most Wanted criminal");
            Assert.IsFalse(TrafficPlan.MayLeaveByGate(new SpawnSpec { group = NpcGroup.Local, nameText = 1663 }), "the Informer");
            Assert.IsFalse(TrafficPlan.MayLeaveByGate(new SpawnSpec { group = NpcGroup.Local, eventTag = 1 }), "an event's ship");
            Assert.IsFalse(TrafficPlan.MayLeaveByGate(new SpawnSpec { group = NpcGroup.Freighter, convoyRole = SpawnSpec.ConvoyFreighter }), "step 59's convoy");
            Assert.IsFalse(TrafficPlan.MayLeaveByGate(new SpawnSpec { group = NpcGroup.Freighter, capital = SpawnSpec.CapitalBattleship }));
            Assert.IsFalse(TrafficPlan.MayLeaveByGate(new SpawnSpec { group = NpcGroup.Gate, escortLeader = new SpawnSpec() }), "an escort");
        }

        [Test]
        public void ConvoyIsOneOrTwoFreightersWithTwoToFourEscorts()
        {
            InFreePlay();
            var sys = TerranSystem();
            Settings.CapitalShips = true;
            var at = new Vector3(0f, 0f, 200000f);
            Random.InitState(41);
            var freighters = new HashSet<int>();
            var escorts = new HashSet<int>();
            for (int n = 0; n < 300; n++)
            {
                var list = TrafficPlan.GateConvoy(Db, sys, at, Vector3.back, Vector3.left, false);   // a capital ship already here
                Assert.That(list.All(s => s.group == NpcGroup.Gate && s.capital == 0));
                var f = list.Where(s => s.freighter).ToList();
                var e = list.Where(s => !s.freighter).ToList();
                freighters.Add(f.Count);
                escorts.Add(e.Count);
                Assert.AreEqual(list.Count, f.Count + e.Count);
                foreach (var s in e)
                {
                    Assert.AreEqual(0, s.race, "escorts of the system's race");
                    Assert.That(f.Contains(s.escortLeader), "each escort follows one of the convoy's freighters");
                    Assert.Less(Vector3.Distance(s.position, at), 7500f, "out of the gate's ring");
                }
                foreach (var s in f) Assert.Less(Vector3.Distance(s.position, at), 7500f);
            }
            CollectionAssert.AreEquivalent(new[] { 1, 2 }, freighters);
            CollectionAssert.AreEquivalent(new[] { 2, 3, 4 }, escorts);
        }

        [Test]
        public void CapitalShipLeadsSomeConvoysWithTheCapitalShipsRule()
        {
            InFreePlay();
            var sys = TerranSystem();
            var at = new Vector3(0f, 0f, 200000f);
            Settings.CapitalShips = false;
            Random.InitState(42);
            for (int n = 0; n < 200; n++)
                Assert.IsFalse(TrafficPlan.GateConvoy(Db, sys, at, Vector3.back, Vector3.left, true).Any(s => s.capital != 0), "the rule off");
            Settings.CapitalShips = true;
            int capitals = 0;
            for (int n = 0; n < 400; n++)
            {
                var list = TrafficPlan.GateConvoy(Db, sys, at, Vector3.back, Vector3.left, true);
                var host = list.FirstOrDefault(s => s.capital != 0);
                if (host == null) continue;
                capitals++;
                Assert.AreEqual(SpawnSpec.CapitalBattleship, host.capital, "a Terran system's");
                Assert.That(Vector3.Distance(host.position, at + Vector3.back * TrafficPlan.GateCapitalClearance), Is.LessThan(1f), "parked past the gate");
                Assert.IsFalse(list.Any(s => s.group == NpcGroup.Gate && s.freighter), "instead of the freighters");
            }
            Assert.That(capitals, Is.InRange(60, 140), "a quarter of the convoys");
        }

        [Test]
        public void EconomyFreightCanOwnCivilianGateArrivals()
        {
            bool economy = World.Traffic.UseEconomyGateFreight(true, false, true);
            Assert.IsTrue(economy);
            Assert.IsTrue(World.Traffic.UseEconomyGateFreight(true, true, false));
            Assert.IsFalse(World.Traffic.UseEconomyGateFreight(true, false, false));
            Assert.IsFalse(World.Traffic.UseEconomyGateFreight(false, true, true));
            InFreePlay();
            var sys = TerranSystem();
            int station = Db.Stations.First(s => s.system == sys.index).index;
            for (int n = 0; n < 40; n++)
                Assert.IsFalse(TrafficPlan.GateArrival(station, sys, Vector3.zero, allowFreighter: !economy).freighter);

            var civilian = TrafficPlan.GateConvoy(Db, sys, Vector3.zero, Vector3.forward, Vector3.right,
                capitalAllowed: false, allowCivilian: !economy);
            Assert.IsEmpty(civilian);
            Assert.IsNotEmpty(TrafficPlan.GateConvoy(Db, sys, Vector3.zero, Vector3.forward, Vector3.right,
                capitalAllowed: false, allowCivilian: true));
        }

        [Test]
        public void LoneArrivalIsAGateFreighterOrFighter()
        {
            InFreePlay();
            var sys = TerranSystem();
            int station = Db.Stations.First(s => s.system == sys.index).index;
            Random.InitState(43);
            int freighters = 0;
            for (int n = 0; n < 200; n++)
            {
                var s = TrafficPlan.GateArrival(station, sys, Vector3.zero);
                Assert.AreEqual(NpcGroup.Gate, s.group);
                if (s.freighter) freighters++;
                else Assert.AreEqual(0, s.race);
            }
            Assert.That(freighters, Is.InRange(70, 130));
        }
    }
}
