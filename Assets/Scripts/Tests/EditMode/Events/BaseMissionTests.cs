// BaseMissionTests.cs
// Feature: docs/notes/multiplayer-progression.md "Squad missions": the remake's own bar missions (Resources/GoF2Base/events,
// BaseContentSource.Missions) are read through the base content like a mod's, compile without a problem (QuestFile), and
// the script runs through the event runner's own parser; each is a bar mission for 1 to 4 pilots with a title, an offer,
// a reward and stations; and a team's pilots each get the reward plus 10 % per squadmate.

using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Events;
using GoF2Remake.Modding;
using NUnit.Framework;
using Newtonsoft.Json.Linq;

namespace GoF2Remake.Tests
{
    public class BaseMissionTests : SandboxTest
    {
        static IEnumerable<string> Names => BaseContentSource.Missions;

        [TestCaseSource(nameof(Names))]
        public void TheMissionCompilesAndRuns(string name)
        {
            var source = new BaseContentSource();
            string text = source.ReadText("events/" + name + ".gof2mission");
            Assert.IsNotNull(text, name + ": in Resources/GoF2Base/events as .gof2mission.bytes");
            Assert.IsTrue(QuestFile.Is(text), "a .gof2mission");
            var problems = new List<string>();
            string script = QuestFile.Compile(text, problems);
            CollectionAssert.IsEmpty(problems, name);
            Assert.IsNull(EventRunner.CheckScript(script), name + ": the runner reads the script");
            var o = JObject.Parse(text);
            if ((string)o["kind"] == "encounter")
            {
                // A random encounter (EventRunnerEncounters): where it happens, nothing offered in a bar.
                CollectionAssert.Contains(new[] { "space", "docked", "any" }, (string)o["where"] ?? "space", name);
                StringAssert.Contains("mission kind encounter", script);
                return;
            }
            Assert.AreEqual("mission", (string)o["kind"]);
            string title = o["title"] is JObject t ? (string)t["en"] : (string)o["title"];
            Assert.IsNotEmpty(title, "a title (English at least)");
            if (o["title"] is JObject each) Assert.AreEqual(14, each.Count, name + ": the title in all 14 languages");
            Assert.IsNotNull(o["offer"]);
            Assert.Greater((int)o["reward"], 0);
            var players = (JArray)o["players"];
            Assert.AreEqual(1, (int)players[0], "a pilot alone can fly it");
            Assert.GreaterOrEqual((int)players[1], 4, "a squad can too");
            Assert.IsNotEmpty((JArray)o["stations"]);
        }

        [Test]
        public void AnEncounterCompiles()
        {
            string text = "{ \"format\": \"gof2mission\", \"kind\": \"encounter\", \"title\": \"A stranger\", \"where\": \"docked\", "
                        + "\"weight\": 5, \"repeat\": 90, \"players\": [1, 6], \"steps\": [ { \"type\": \"radio\", \"text\": \"Hello.\" } ] }";
            var problems = new List<string>();
            string script = QuestFile.Compile(text, problems);
            CollectionAssert.IsEmpty(problems);
            Assert.IsNull(EventRunner.CheckScript(script));
            StringAssert.Contains("mission kind encounter", script);
            StringAssert.Contains("mission where docked", script);
            StringAssert.Contains("mission weight 5", script);
            StringAssert.Contains("mission repeat 90", script);
        }

        [Test]
        public void TheyAreListedWithTheEvents()
        {
            var listed = EventRunner.List();
            foreach (string name in Names) CollectionAssert.Contains(listed, name);
        }
    }
}
