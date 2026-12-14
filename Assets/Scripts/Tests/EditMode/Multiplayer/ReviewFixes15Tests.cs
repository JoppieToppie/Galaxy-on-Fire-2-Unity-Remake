using System.Collections.Generic;
using System.Reflection;
using System.Text;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using GoF2Remake.Multiplayer;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class ReviewFixes15Tests : SandboxTest
    {
        const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;

        [Test]
        public void WinWithoutKillsAppearsOnLeaderboard()
        {
            var index = typeof(NetProfiles).GetField("index", Hidden);
            var enabled = typeof(NetProfiles).GetField("configured", Hidden);
            var dedicated = typeof(NetGame).GetProperty("Dedicated");
            object oldIndex = index.GetValue(null), oldEnabled = enabled.GetValue(null);
            bool wasDedicated = NetGame.Dedicated;
            try
            {
                index.SetValue(null, JsonUtility.FromJson("{\"accounts\":[{\"name\":\"Pilot77\",\"arenaWins\":1}]}", index.FieldType));
                enabled.SetValue(null, true);
                dedicated.SetValue(null, true);
                StringAssert.Contains("Pilot77", NetProfiles.Leaderboard());
            }
            finally
            {
                index.SetValue(null, oldIndex);
                enabled.SetValue(null, oldEnabled);
                dedicated.SetValue(null, wasDedicated);
            }
        }

        [Test]
        public void PublicWorldFitsTransportWithLargeEvents()
        {
            var board = new WorldPublic();
            for (int i = 0; i < 8; i++)
                board.events.Add(new WorldEventPublic { id = i, state = i < 3 ? 1 : 2, text = new string('界', 160) });
            string json = NetWorld.PublicJson(board);
            Assert.LessOrEqual(Encoding.UTF8.GetByteCount(json), 4000);
            Assert.AreEqual(0, JsonUtility.FromJson<WorldPublic>(json).events[0].id);
        }

        [Test]
        public void LargeBoardKeepsEveryActiveEncounter()
        {
            var board = new WorldPublic();
            for (int i = 0; i < 48; i++) board.events.Add(new WorldEventPublic { id = i, state = 1 });
            string json = NetWorld.PublicJson(board);
            Assert.Greater(Encoding.UTF8.GetByteCount(json), 4000);
            Assert.AreEqual(48, JsonUtility.FromJson<WorldPublic>(json).events.Count);
            string payload = new string('界', 1299) + "🚀" + json;
            var parts = NetState.WorldParts(payload);
            foreach (string part in parts)
            {
                Assert.LessOrEqual(Encoding.UTF8.GetByteCount(part), 4000);
                Assert.IsFalse(char.IsHighSurrogate(part[part.Length - 1]));
            }
            Assert.AreEqual(payload, string.Concat(parts));
        }

        [Test]
        public void RewardTierIsExactAtBoundaries()
        {
            Assert.AreEqual(29, NetWorld.RewardTier(29, 100, 100));
            Assert.AreEqual(99, NetWorld.RewardTier(long.MaxValue - 1, long.MaxValue, 100));
        }

        static WorldOperationDef Operation(string climax) => new WorldOperationDef
        {
            key = "a", climax = climax,
            phases = new List<WorldPhaseDef> { new WorldPhaseDef { goal = "kills", target = 1 } }
        };

        [Test]
        public void MissingClimaxKeepsPreviousOperation()
        {
            var events = WorldDefs.Events.ToArray();
            var operations = WorldDefs.Operations.ToArray();
            var problems = WorldDefs.Problems.ToArray();
            try
            {
                WorldDefs.Events.Clear();
                WorldDefs.Operations.Clear();
                WorldDefs.Events.Add(new WorldEventDef { key = "battle" });
                var file = new WorldDefsFile();
                file.operations.Add(Operation("battle"));
                Assert.IsTrue(WorldDefs.Add(JsonUtility.ToJson(file), "first"));
                var original = WorldDefs.Operation("a");
                Assert.IsNotNull(original);
                file.operations[0] = Operation("missing");
                Assert.IsTrue(WorldDefs.Add(JsonUtility.ToJson(file), "override"));
                Assert.AreNotSame(original, WorldDefs.Operation("a"));
                WorldDefs.ResolveOperations();
                Assert.AreSame(original, WorldDefs.Operation("a"));
            }
            finally
            {
                WorldDefs.Events.Clear();
                WorldDefs.Events.AddRange(events);
                WorldDefs.Operations.Clear();
                WorldDefs.Operations.AddRange(operations);
                WorldDefs.Problems.Clear();
                WorldDefs.Problems.AddRange(problems);
            }
        }

        [Test]
        public void NegativeBattleBudgetIsClamped()
        {
            var def = new WorldEventDef { key = "waves", budgetPerPlayer = -15 };
            Assert.IsNull(WorldDefs.Check(def));
            Assert.AreEqual(0, def.budgetPerPlayer);
        }

        [Test]
        public void MissingNumericDeliveryItemIsRejected()
        {
            var db = typeof(NetGame).GetField("db", Hidden);
            var revision = typeof(NetGame).GetField("dbMods", Hidden);
            object old = db.GetValue(null), previous = revision.GetValue(null);
            try
            {
                var table = new Database();
                typeof(Database).GetProperty("Economy").SetValue(table, Session.Economy);
                db.SetValue(null, table);
                revision.SetValue(null, ModManager.Revision);
                var op = Operation("");
                op.phases[0].goal = "deliver";
                op.phases[0].item = int.MaxValue;
                StringAssert.Contains("unknown delivery item", WorldDefs.CheckOperation(op));
            }
            finally { db.SetValue(null, old); revision.SetValue(null, previous); }
        }

        [Test]
        public void MarketProceedsKeepIntegerPrecision()
        {
            Assert.AreEqual(9500000000000L, NetWorld.SellerProceeds(10000000000000L));
            Assert.AreEqual(18, NetWorld.SellerProceeds(19));
        }

        [Test]
        public void ClimaxUsesOperationStation()
        {
            var def = new WorldEventDef { station = 5 };
            Assert.AreEqual(2, NetWorld.EventStation(def, 2, true));
            Assert.AreEqual(5, NetWorld.EventStation(def, 2, false));
        }

        [Test]
        public void TargetAtUnitScaleIsExact()
        {
            Assert.AreEqual(16777217L, NetWorld.PhaseTarget(16777217, 1f));
        }

        [Test]
        public void ResponseIdsAreUniqueAndBelowNext()
        {
            const string job = "{\"Offer\":{\"id\":1}}";
            Assert.Throws<JsonSerializationException>(() => NpcActivity.Read("{\"NextResponseId\":1,\"Responses\":[" + job + "]}"));
            Assert.Throws<JsonSerializationException>(() => NpcActivity.Read("{\"NextResponseId\":2,\"Responses\":[" + job + "," + job + "]}"));
            Assert.AreEqual(2, NpcActivity.Read("{\"NextResponseId\":2,\"Responses\":[" + job + "]}").NextResponseId);
        }

        [Test]
        public void DeliveryDoesNotNeedNewPilotIds()
        {
            var activity = new NpcActivity { NextId = 199999998 };
            var group = new NpcActivity.Group
            {
                Home = "a", Mine = "b", Faction = "c", Miner = new NpcActivity.Pilot(1, "c"),
                Escort = new NpcActivity.Pilot(2, "c"), Job = NpcActivity.Task.Arriving, Ore = 5
            };
            activity.Groups.Add(group);
            Assert.IsTrue(activity.Step(new NpcActivity.Route { Home = "a", Mine = "b", Faction = "c" }, _ => false, _ => 0));
            Assert.AreEqual(5, group.Delivered);
            Assert.AreEqual(199999998, activity.NextId);
        }
    }
}
