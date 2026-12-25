// WorldDefsTests.cs
// Feature: docs/notes/multiplayer-progression.md "World events", "Operations", "Making your own": the world director's
// data (WorldDefs, .gof2world files): the game's own (Resources/GoF2World/builtin.json) are all valid, their bosses are
// NPC ship types that exist, every operation's climax is a world event and its goals are kinds the server counts; a file's
// entry replaces a built-in of the same key; a broken entry is reported, not loaded.

using System.Linq;
using GoF2Remake.Multiplayer;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class WorldDefsTests : SandboxTest
    {
        static readonly string[] Goals = { "deliver", "kills", "pirates", "ore", "missions", "profit", "fund" };

        [Test]
        public void TheBuiltInsAreValid()
        {
            WorldDefs.Load();
            CollectionAssert.IsEmpty(WorldDefs.Problems);
            Assert.GreaterOrEqual(WorldDefs.Events.Count, 5);
            Assert.GreaterOrEqual(WorldDefs.Operations.Count, 3);
            foreach (var e in WorldDefs.Events)
            {
                Assert.IsNull(WorldDefs.Check(e), e.key);
                if (!string.IsNullOrEmpty(e.boss)) Assert.IsNotNull(Modding.ModNpcShips.Get(e.boss), $"{e.key}: the boss type {e.boss}");
                Assert.IsNotEmpty(e.title);
            }
            Assert.IsTrue(WorldDefs.Events.Any(e => e.kind == "fleet"), "a fleet battle");
            Assert.IsTrue(WorldDefs.Events.Any(e => e.weight > 0), "something for the skirmishes");
            foreach (var o in WorldDefs.Operations)
            {
                Assert.IsNotNull(WorldDefs.Event(o.climax), $"{o.key}: its climax {o.climax}");
                foreach (var p in o.phases) CollectionAssert.Contains(Goals, p.goal, $"{o.key}: a goal kind");
                Assert.IsNotEmpty(o.title);
            }
        }

        [Test]
        public void TheHeistAndTheNemesisAreBuiltIn()
        {
            WorldDefs.Load();
            var heist = WorldDefs.Event("hot_cargo");
            Assert.IsNotNull(heist);
            Assert.AreEqual("heist", heist.kind);
            Assert.Greater(heist.weight, 0, "picked as a skirmish");
            var nemesis = WorldDefs.Event(NetWorld.NemesisKey);
            Assert.IsNotNull(nemesis);
            Assert.AreEqual("nemesis", nemesis.kind);
            Assert.AreEqual(0, nemesis.weight, "only raised by a pilot's death, never picked");
            Assert.IsNotNull(Modding.ModNpcShips.Get(nemesis.boss), "its boss is an NPC ship type");
        }

        [Test]
        public void RecordTimesReadAsMinutesAndSeconds()
        {
            Assert.AreEqual("1:05.3", NetWorld.RecordValue(65.3, false));
            Assert.AreEqual("0:09.0", NetWorld.RecordValue(9, false));
        }

        [Test]
        public void TheContactsFinalesAreWorldEvents()
        {
            WorldDefs.Load();
            var finales = WorldDefs.Events.Where(e => e.key.StartsWith("contact_")).ToList();
            Assert.AreEqual(10, finales.Count, "one per contact");
            var events = Events.EventRunner.List();
            foreach (var e in finales)
            {
                Assert.AreEqual("graph", e.kind, e.key);
                Assert.GreaterOrEqual(e.station, 0, e.key + ": at the contact's station");
                CollectionAssert.Contains(events, e.graph, e.key + ": its mission");
            }
        }

        [Test]
        public void AFileReplacesABuiltInAndBrokenEntriesAreReported()
        {
            WorldDefs.Load();
            int events = WorldDefs.Events.Count;
            Assert.IsTrue(WorldDefs.Add("{\"events\":[{\"key\":\"pirate_raid\",\"title\":\"Big Raid\",\"budget\":99},"
                                        + "{\"key\":\"bad\",\"kind\":\"dance\"},{\"key\":\"my_graph\",\"kind\":\"graph\",\"graph\":\"waves\"}]}", "test"));
            Assert.AreEqual(events + 1, WorldDefs.Events.Count, "one replaced, one new, one refused");
            Assert.AreEqual("Big Raid", WorldDefs.Event("pirate_raid").title);
            Assert.AreEqual(99, WorldDefs.Event("pirate_raid").budget);
            Assert.IsNull(WorldDefs.Event("bad"));
            Assert.IsTrue(WorldDefs.Problems.Any(p => p.Contains("bad")));
            Assert.IsFalse(WorldDefs.Add("{ not json", "broken"));
            Assert.IsTrue(WorldDefs.Problems.Any(p => p.StartsWith("broken")));
        }

        [Test]
        public void OperationsCanBeRemovedReplacedAndRetuned()
        {
            WorldDefs.Load();
            Assert.IsTrue(WorldDefs.Add("{\"removeOperations\":[\"black_sun\"],\"removeEvents\":[\"pirate_raid\"]," +
                "\"operations\":[{\"key\":\"custom_service\",\"station\":78,\"restHours\":2,\"climaxIntervalMinutes\":0," +
                "\"creditsPerTier\":4000,\"phases\":[{\"goal\":\"missions\",\"target\":5,\"hours\":12,\"rewardMultiplier\":2}]}]}", "test"));
            Assert.IsNull(WorldDefs.Operation("black_sun"));
            Assert.IsNull(WorldDefs.Event("pirate_raid"));
            var op = WorldDefs.Operation("custom_service");
            Assert.IsNotNull(op);
            Assert.AreEqual(78, op.station);
            Assert.AreEqual(2f, op.restHours);
            Assert.AreEqual(4000, op.creditsPerTier);
            Assert.AreEqual(12f, op.phases[0].hours);
            Assert.AreEqual(2f, op.phases[0].rewardMultiplier);
            Assert.AreEqual(5, op.rewardTiers);
            Assert.IsTrue(WorldDefs.Add("{\"operations\":[{\"key\":\"custom_service\",\"phases\":[{\"goal\":\"invalid\"}]}]}", "test"));
            Assert.AreSame(op, WorldDefs.Operation("custom_service"), "invalid replacement leaves the valid definition intact");
            Assert.IsTrue(WorldDefs.Problems.Any(p => p.Contains("unknown goal")));
        }

        [Test]
        public void ValuesAreKeptInTheirRanges()
        {
            var e = new WorldEventDef { key = "x", minutes = 9999, maxAlive = 500, alive = 400, hull = 0f, winBonus = 5f };
            Assert.IsNull(WorldDefs.Check(e));
            Assert.AreEqual(180, e.minutes);
            Assert.AreEqual(40, e.maxAlive);
            Assert.AreEqual(40, e.alive);
            Assert.AreEqual(0.1f, e.hull, 1e-4f);
            Assert.AreEqual(1f, e.winBonus);
        }

        [Test]
        public void GoalTexts()
        {
            Assert.AreEqual("Destroy 400 hostile ships", NetWorld.GoalText("kills", 400, -1, -1));
            StringAssert.EndsWith("t of ore", NetWorld.GoalText("ore", 1500, -1, -1));
        }

        [Test]
        public void APickByWeight()
        {
            var rng = new System.Random(1);
            var list = new System.Collections.Generic.List<int> { 0, 5, 0 };
            for (int i = 0; i < 20; i++) Assert.AreEqual(5, WorldDefs.Pick(list, x => x, rng));
            Assert.AreEqual(0, WorldDefs.Pick(new System.Collections.Generic.List<int> { 0 }, x => x, rng), "none has weight: the default");
        }
    }
}
