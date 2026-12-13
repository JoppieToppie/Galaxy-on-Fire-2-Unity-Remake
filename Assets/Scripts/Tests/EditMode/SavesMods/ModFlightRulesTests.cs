// ModFlightRulesTests.cs
// Feature: CLAUDE.md "Mods" > Flight rules (Flight.FlightRules, ModFlight: a mod's flight.json for every ship, ships.json
// "flight": { "rules" } for one). Expected values: the numbers written into the mod, the ship's winning over flight.json,
// a value past its [Range] clamped to it, and FlightRules.Default untouched without a mod.

using System.Linq;
using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ModFlightRulesTests : SavesModsTest
    {
        const string Mod = "t_flightrules";

        [Test]
        public void LogisticsReadinessIsBoundedAndTracksStockProductionAndSupplyDepth()
        {
            Assert.AreEqual(100, NpcFactionWar.Campaign.SupplyReadiness(0, 0, 0, 0, 30));
            Assert.AreEqual(70, NpcFactionWar.Campaign.SupplyReadiness(0, 100, 0, 10, 30));
            Assert.AreEqual(100, NpcFactionWar.Campaign.SupplyReadiness(100, 100, 10, 10, 30));
            Assert.AreEqual(130, NpcFactionWar.Campaign.SupplyReadiness(200, 100, 20, 10, 30));
            Assert.AreEqual(100, NpcFactionWar.Campaign.SupplyReadiness(0, 100, 0, 10, 0));
            Assert.Greater(NpcFactionWar.Campaign.SupplyReadiness(100, 100, 10, 10, 30, 3),
                NpcFactionWar.Campaign.SupplyReadiness(100, 100, 10, 10, 30));
        }

        [Test]
        public void StrategyPrefersMajorityCapturesAndIndustrialTargetsWithoutExcludingWeakFactions()
        {
            double baseline = NpcFactionWar.Campaign.StrategicWeight(0, 4, 1, 0, 100, 100);
            Assert.Greater(NpcFactionWar.Campaign.StrategicWeight(2, 4, 1, 0, 100, 100), baseline);
            Assert.Greater(NpcFactionWar.Campaign.StrategicWeight(0, 4, 5, 1000, 100, 100), baseline);
            double weak = NpcFactionWar.Campaign.StrategicWeight(0, 4, 1, 0, 70, 130);
            Assert.Greater(weak, 0d);
            Assert.Less(weak, baseline);
            Assert.Greater(NpcFactionWar.Campaign.AttritionWeight(true, 70, 130),
                NpcFactionWar.Campaign.AttritionWeight(false, 70, 130));
            var battle = new NpcFactionWar.Battle(1, 2, 3, 0, 1, 20, 1000, defenderSupply: 70, attackerSupply: 130);
            Assert.AreEqual(0.85f, battle.EquipmentFactor(true), 0.00001f);
            Assert.AreEqual(1.15f, battle.EquipmentFactor(false), 0.00001f);
        }

        [Test]
        public void ChokepointsMeasureDisconnectedEnemyTerritoryNotGateCount()
        {
            var graph = new Dictionary<int, HashSet<int>>();
            void Link(int a, int b)
            {
                if (!graph.TryGetValue(a, out var x)) graph[a] = x = new HashSet<int>();
                if (!graph.TryGetValue(b, out var y)) graph[b] = y = new HashSet<int>();
                x.Add(b); y.Add(a);
            }
            // 0--1--2--3, plus a detached enclave 4--5 and another branch 1--6.
            Link(0, 1); Link(1, 2); Link(2, 3); Link(4, 5); Link(1, 6);
            var owners = Enumerable.Range(0, 7).ToDictionary(x => x, x => 1);
            Assert.AreEqual(2, NpcFactionWar.Campaign.ChokepointImpact(1, 1, graph, owners));
            Assert.AreEqual(0, NpcFactionWar.Campaign.ChokepointImpact(0, 1, graph, owners));
            // Losing majority does not remove the value of consolidating the last hostile orbit.
            owners[1] = 0;
            Assert.AreEqual(2, NpcFactionWar.Campaign.ChokepointImpact(1, 1, graph, owners));
            // A bypass through enemy-owned territory eliminates the cutoff.
            Link(0, 2); Link(6, 3);
            Assert.AreEqual(0, NpcFactionWar.Campaign.ChokepointImpact(1, 1, graph, owners));
            // A bypass through a third faction is not a friendly corridor.
            owners[2] = 2;
            Assert.AreEqual(1, NpcFactionWar.Campaign.ChokepointImpact(1, 1, graph, owners));
        }

        [Test]
        public void ChokepointsGetGreaterPriorityForLargerCutoffs()
        {
            Assert.AreEqual(1d, NpcFactionWar.Campaign.ChokepointMultiplier(0, 300));
            Assert.AreEqual(4d, NpcFactionWar.Campaign.ChokepointMultiplier(1, 300));
            Assert.AreEqual(7d, NpcFactionWar.Campaign.ChokepointMultiplier(4, 300));
            Assert.AreEqual(10d, NpcFactionWar.Campaign.ChokepointMultiplier(100, 300));
            Assert.AreEqual(1d, NpcFactionWar.Campaign.ChokepointMultiplier(4, 0));
            Assert.Greater(NpcFactionWar.Campaign.StrategicWeight(3, 4, 2, 0, 100, 100, chokeImpact: 2),
                NpcFactionWar.Campaign.StrategicWeight(3, 4, 6, 1000, 100, 100));
        }

        [Test]
        public void StrategicSystemsRemainPriorityUntilEveryWarOrbitIsHeld()
        {
            Assert.IsFalse(NpcFactionWar.Campaign.ConsolidationObjective(0, 4, 3, 0, false));
            Assert.IsTrue(NpcFactionWar.Campaign.ConsolidationObjective(1, 4, 3, 0, false));
            Assert.IsTrue(NpcFactionWar.Campaign.ConsolidationObjective(3, 4, 3, 0, false));
            Assert.IsFalse(NpcFactionWar.Campaign.ConsolidationObjective(4, 4, 3, 0, false));
            Assert.IsFalse(NpcFactionWar.Campaign.ConsolidationObjective(3, 4, 1, 0, false));
            Assert.IsTrue(NpcFactionWar.Campaign.ConsolidationObjective(3, 4, 1, 10, false));
            Assert.IsTrue(NpcFactionWar.Campaign.ConsolidationObjective(3, 4, 0, 0, true));

            double majority = NpcFactionWar.Campaign.StrategicWeight(2, 4, 3, 0, 100, 100);
            double finish = NpcFactionWar.Campaign.StrategicWeight(3, 4, 3, 0, 100, 100);
            Assert.Greater(finish, majority);
            Assert.Greater(finish, NpcFactionWar.Campaign.StrategicWeight(0, 4, 3, 0, 100, 100));
            Assert.Greater(finish, NpcFactionWar.Campaign.StrategicWeight(3, 4, 1, 0, 100, 100));
        }

        [Test]
        public void ConsolidationPreferenceIsConfigurableAndFallsBackWhenNoTargetExists()
        {
            Assert.IsTrue(NpcFactionWar.Campaign.PreferConsolidation(true, 90, 0.89));
            Assert.IsFalse(NpcFactionWar.Campaign.PreferConsolidation(true, 90, 0.90));
            Assert.IsFalse(NpcFactionWar.Campaign.PreferConsolidation(false, 100, 0));
            Assert.IsFalse(NpcFactionWar.Campaign.PreferConsolidation(true, 0, 0));
            Assert.IsTrue(NpcFactionWar.Campaign.PreferConsolidation(true, 100, 1));
            WriteMod("war", Mod, "1.0", "",
                ("npc-faction-war.json", "{ 'enabled': true, 'strategicSystems': [3], 'consolidationPriorityPercent': 75 }"));
            ScanAndEnable(Mod);
            var db = Database.Load();
            Assert.AreEqual(75, GoF2Remake.Modding.ModNpcFactionWar.ConsolidationPriorityPercent);
            Assert.IsTrue(GoF2Remake.Modding.ModNpcFactionWar.IsStrategicSystem(db.Systems.Find(s => s.index == 3)));
            Assert.IsFalse(GoF2Remake.Modding.ModNpcFactionWar.IsStrategicSystem(db.Systems.Find(s => s.index == 13)));
            Assert.IsFalse(GoF2Remake.Modding.ModNpcFactionWar.CanContest(db.Systems.Find(s => s.index == 3)),
                "designation cannot override core protection");
        }

        [Test]
        public void ExplicitFrontlinesOverrideDefaultHubsButNotExclusionsOrSecurity()
        {
            WriteMod("war", Mod, "1.0", "",
                ("npc-faction-war.json", "{ 'enabled': true, 'dynamicFrontlines': false, 'frontlineSystems': [3, 14, 30, 31, 13], 'excludedSystems': [30], 'coreSystems': [31] }"));
            ScanAndEnable(Mod);
            var db = Database.Load();
            var campaign = new NpcFactionWar.Campaign();
            Assert.IsTrue(campaign.IsFrontline(db, db.Systems.Find(s => s.index == 3)));
            Assert.IsTrue(campaign.IsFrontline(db, db.Systems.Find(s => s.index == 13)));
            Assert.IsFalse(campaign.IsFrontline(db, db.Systems.Find(s => s.index == 8)));
            Assert.IsFalse(campaign.IsFrontline(db, db.Systems.Find(s => s.index == 14)));
            Assert.IsFalse(campaign.IsFrontline(db, db.Systems.Find(s => s.index == 30)));
            Assert.IsFalse(campaign.IsFrontline(db, db.Systems.Find(s => s.index == 31)));
            var hub = db.Systems.Find(s => s.index == 3);
            Assert.IsTrue(campaign.TryStart(db, hub.stations[0], 1000, out var battle));
            Assert.AreEqual(0, battle.attacker);
        }

        [Test]
        public void DynamicFrontlinesRemainTheDefaultAndCanBeExcluded()
        {
            WriteMod("war", Mod, "1.0", "",
                ("npc-faction-war.json", "{ 'enabled': true, 'excludedSystems': [31] }"));
            ScanAndEnable(Mod);
            var db = Database.Load();
            var campaign = new NpcFactionWar.Campaign();
            Assert.IsTrue(GoF2Remake.Modding.ModNpcFactionWar.DynamicFrontlines);
            Assert.IsTrue(campaign.IsFrontline(db, db.Systems.Find(s => s.index == 30)));
            Assert.IsFalse(campaign.IsFrontline(db, db.Systems.Find(s => s.index == 31)));
            Assert.IsFalse(campaign.IsFrontline(db, db.Systems.Find(s => s.index == 3)));
        }

        [Test]
        public void ClassifiedHullDefaultsToEqualDirectionalSpeed()
        {
            Assert.IsTrue(GoF2Remake.Modding.ModFlight.RulesFor(new ShipData { shipClass = "interceptor" }).equalDirectionalTopSpeed);
            Assert.IsFalse(GoF2Remake.Modding.ModFlight.RulesFor(new ShipData()).equalDirectionalTopSpeed);
            Assert.IsFalse(FlightRules.Default.equalDirectionalTopSpeed);
        }

        [TestCase(40f, 0.75f)]
        [TestCase(120f, 0f)]
        [TestCase(180f, 0f)]
        public void PercentageHandlingUpgradesScaleActualFlightWithoutChangingHullBalance(float handling, float mass)
        {
            FlightModel Model(int upgrades)
            {
                var model = new FlightModel { FreeFlight = true, Mass = mass };
                var rules = FlightRules.Default.Clone();
                rules.percentageHandlingUpgrades = true;
                rules.equalDirectionalTopSpeed = true;
                rules.freePitchRateDeg = 90f;
                rules.freeYawRateDeg = 45f;
                rules.freeRollRateDeg = 120f;
                model.Configure(new FlightStats { handling = handling, handlingUpgrades = upgrades, rules = rules });
                return model;
            }
            var plain = Model(0);
            var upgraded = Model(1);
            Assert.AreEqual(plain.Handling, upgraded.Handling);
            Assert.AreEqual(plain.TopSpeed, upgraded.TopSpeed);
            Assert.AreEqual(plain.Inertia, upgraded.Inertia);
            var steering = new FlightModel.FreeInput { aim = Vector2.one, roll = 1f };
            var first = plain.StepFree(steering, 1f, Quaternion.identity, Vector3.up, Vector3.right);
            var firstUpgraded = upgraded.StepFree(steering, 1f, Quaternion.identity, Vector3.up, Vector3.right);
            Assert.AreEqual(first.pitchDeg * 1.1025f, firstUpgraded.pitchDeg, 0.00001f);
            Assert.AreEqual(first.yawDeg * 1.1025f, firstUpgraded.yawDeg, 0.00001f);
            Assert.AreEqual(first.rollDeg * 1.1025f, firstUpgraded.rollDeg, 0.00001f);
            var full = plain.StepFree(steering, 100000f, Quaternion.identity, Vector3.up, Vector3.right);
            var fullUpgraded = upgraded.StepFree(steering, 100000f, Quaternion.identity, Vector3.up, Vector3.right);
            Assert.AreEqual(full.pitchDeg * 1.05f, fullUpgraded.pitchDeg, 2f);
            Assert.AreEqual(full.yawDeg * 1.05f, fullUpgraded.yawDeg, 2f);
            Assert.AreEqual(full.rollDeg * 1.05f, fullUpgraded.rollDeg, 2f);
            foreach (var input in new[] {
                new FlightModel.FreeInput { thrust = 1f }, new FlightModel.FreeInput { thrust = -1f },
                new FlightModel.FreeInput { strafe = 1f }, new FlightModel.FreeInput { hover = 1f } })
            {
                plain = Model(0); upgraded = Model(1);
                plain.StepFree(input, 10f, Quaternion.identity, Vector3.up, Vector3.right);
                upgraded.StepFree(input, 10f, Quaternion.identity, Vector3.up, Vector3.right);
                Assert.Greater(plain.FreeVelocity.magnitude, 0f);
                Assert.AreEqual(plain.FreeVelocity.magnitude * 1.03f, upgraded.FreeVelocity.magnitude, 0.00001f);
            }
        }

        [Test]
        public void ClassifiedShipsUsePercentageUpgradesAndUnclassifiedShipsKeepLegacy()
        {
            var rules = GoF2Remake.Modding.ModFlight.RulesFor(new ShipData { shipClass = "interceptor" });
            Assert.IsTrue(rules.percentageHandlingUpgrades);
            Assert.IsFalse(FlightRules.Default.percentageHandlingUpgrades);
            var model = new FlightModel();
            model.Configure(new FlightStats { handling = 100, handlingUpgrades = 3, rules = rules });
            Assert.AreEqual(1.15f, model.HandlingTurnUpgradeScale, 0.00001f);
            Assert.AreEqual(1.15f, model.HandlingResponseUpgradeScale, 0.00001f);
            Assert.AreEqual(1.09f, model.HandlingAccelerationUpgradeScale, 0.00001f);
            model.Configure(new FlightStats { handling = 100, handlingUpgrades = 1 });
            Assert.AreEqual(24f, model.Handling, 0.00001f);
            Assert.AreEqual(1f, model.HandlingTurnUpgradeScale);
        }

        [Test]
        public void FlightJsonAndAShipsRulesReachTheFlightModel()
        {
            Assert.AreSame(FlightRules.Default, Database.BuildFlightStats(Database.Load().Ship(0), null).rules, "no mod: the defaults");

            string dir = WriteMod("flightrules", Mod, "1.0", "",
                ("flight.json", "{ 'baseSpeed': 3, 'freeTurnRateDeg': 5000, 'truncateBoostSpeed': false, 'nope': 1 }"),
                ("ships.json", "[ { 'id': 'tank', 'model': 't.glb', 'name': 'Tank', 'price': 80000, 'armor': 100, 'cargo': 30, "
                             + "'slots': { 'primary': 2, 'equipment': 3 }, 'flight': { 'rules': { 'baseSpeed': 4, 'dodgeDurationMs': 600 } } } ]"));
            WriteFile(dir, "t.glb", Dummy);
            ScanAndEnable(Mod);
            var mod = Installed(Mod);
            Assert.IsFalse(mod.Broken, AllMessages(mod));
            Assert.IsTrue(mod.Warnings.Any(w => w.Contains("unknown flight rule \"nope\"")), AllMessages(mod));
            Assert.IsTrue(mod.Warnings.Any(w => w.Contains("freeTurnRateDeg") && w.Contains("clamped")), AllMessages(mod));

            var db = Database.Load();
            var other = Database.BuildFlightStats(db.Ship(0), null).rules;
            Assert.AreEqual(3f, other.baseSpeed, "flight.json: every ship");
            Assert.AreEqual(2000f, other.freeTurnRateDeg, "clamped to its range");
            Assert.IsFalse(other.truncateBoostSpeed);
            Assert.AreEqual(FlightRules.Default.turnRampBase, other.turnRampBase, "the rest the game's");

            var tank = Database.BuildFlightStats(db.Ships.First(s => s.name == "Tank"), null);
            Assert.AreEqual(4f, tank.rules.baseSpeed, "the ship's own wins");
            Assert.AreEqual(2000f, tank.rules.freeTurnRateDeg, "flight.json under it");
            var model = new FlightModel();
            model.Configure(tank);
            Assert.AreEqual(4f, model.TopSpeed);
            Assert.AreEqual(2f, FlightRules.Default.baseSpeed, "the defaults never change");

            var dodge = new Maneuver { durationMs = tank.rules.dodgeDurationMs };
            dodge.Start(1);
            dodge.Step(599f, 20f, out _, out _, out _);
            Assert.IsTrue(dodge.Active);
            dodge.Step(1f, 20f, out _, out _, out _);
            Assert.IsFalse(dodge.Active, "the ship's 600 ms dodge");
        }
    }
}
