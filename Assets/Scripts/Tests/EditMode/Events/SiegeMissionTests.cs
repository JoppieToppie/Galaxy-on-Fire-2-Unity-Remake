using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GoF2Remake.Events;
using GoF2Remake.Modding;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class SiegeMissionTests : SandboxTest
    {
        const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        // The real compiler/interpreter, without spawning the mission's ships or sending commands to a player.
        static object Run(string script)
        {
            object[] args = { script, null };
            var compile = typeof(EventRunner).GetMethod("Compile", Members, null,
                new[] { typeof(string), typeof(string).MakeByRefType() }, null);
            object program = compile.Invoke(null, args);
            Assert.IsNull(args[1]);
            var type = typeof(EventRunner).GetNestedType("EventRun", BindingFlags.NonPublic);
            var run = Activator.CreateInstance(type, Members, null,
                new object[] { "siege regression", program, null, null, 78, null, new Dictionary<string, double>() }, null);
            var threads = (IList)type.GetField("threads", Members).GetValue(run);
            type.GetMethod("Run", Members).Invoke(run, new object[] { threads[0], 0f });
            return run;
        }

        static double Probe(object run, string expression) =>
            (double)run.GetType().GetMethod("Probe", Members).Invoke(run, new object[] { expression });
        static void Set(object run, string name, int value) =>
            run.GetType().GetMethod("SetVar", Members).Invoke(run, new object[] { name, (double)value });
        static void Wave(object run, int wave) => Set(run, "wave", wave);
        static JObject Mission() => JObject.Parse(new BaseContentSource().ReadText("events/siege_breakers.gof2mission"));
        static JObject Waves() => ((JArray)Mission()["steps"]).OfType<JObject>().Single(s => (string)s["type"] == "repeat");

        [Test]
        public void TheEventInterpreterCountsFiveRepeatsFromOne()
        {
            var run = Run("set digits = 0\nrepeat 5 as wave\nset digits = digits * 10 + wave\nend\nwait 3600");
            Assert.AreEqual(12345d, Probe(run, "digits"));
        }

        [Test]
        public void GauntletRoundsUseOneBasedLabelsRewardsAndTotal()
        {
            var mission = JObject.Parse(new BaseContentSource().ReadText("events/the_gauntlet.gof2mission"));
            var repeat = ((JArray)mission["steps"]).OfType<JObject>().Single(s => (string)s["type"] == "repeat");
            Assert.AreEqual(7, (int)repeat["count"]);
            var steps = (JArray)repeat["steps"];
            var reward = steps.OfType<JObject>().Single(s => (string)s["type"] == "reward");
            var labels = new[] { (JObject)steps[0]["title"], (JObject)steps[1]["text"], (JObject)reward["title"] };
            Assert.AreEqual("6000 * round", (string)reward["credits"]);
            var run = Run("set cleared = 0\nrepeat 7 as round\nset cleared = round\nend\nwait 3600");
            for (int round = 1; round <= 7; round++)
            {
                Set(run, "round", round);
                foreach (var label in labels)
                    foreach (var language in label.Properties())
                    {
                        var expressions = Regex.Matches((string)language.Value, @"\{([^{}]+)\}");
                        Assert.IsNotEmpty(expressions, language.Name + ": round label has a counter");
                        Assert.AreEqual((double)round, Probe(run, expressions[0].Groups[1].Value),
                            language.Name + ": displayed round " + round);
                    }
                Assert.AreEqual(6000d * round, Probe(run, (string)reward["credits"]));
            }
            Assert.AreEqual(7d, Probe(run, "cleared"));
        }

        [Test]
        public void EveryLocalizedSiegeLabelShowsWavesOneThroughFive()
        {
            var waves = Waves();
            Assert.AreEqual(5, (int)waves["count"]);
            var steps = (JArray)waves["steps"];
            var labels = new[] { (JObject)steps[0]["title"], (JObject)steps[1]["text"] };
            var run = Run("wait 3600");
            for (int wave = 1; wave <= 5; wave++)
            {
                Wave(run, wave);
                foreach (var label in labels)
                    foreach (var language in label.Properties())
                    {
                        var expressions = Regex.Matches((string)language.Value, @"\{([^{}]+)\}");
                        Assert.AreEqual(1, expressions.Count, language.Name + ": one displayed wave number");
                        Assert.AreEqual((double)wave, Probe(run, expressions[0].Groups[1].Value),
                            language.Name + ": displayed wave " + wave);
                    }
            }
        }

        [Test]
        public void FlagshipIsLastWithRepairsAfterEveryEarlierWave()
        {
            var branches = ((JArray)Waves()["steps"]).OfType<JObject>().Where(s => (string)s["type"] == "if").ToArray();
            var first = branches[0];
            var middle = (JObject)first["else"][0];
            var repair = branches[1];
            Assert.IsTrue(repair["then"].OfType<JObject>().Any(step => (string)step["type"] == "heal"), "the repair branch heals");
            static List<JObject> Ships(JToken steps) => steps.OfType<JObject>()
                .Where(step => (string)step["type"] == "fight")
                .SelectMany(step => step["ships"].OfType<JObject>()).ToList();
            var scouts = Ships(first["then"]);
            var flagship = Ships(middle["else"]);
            Assert.IsNotEmpty(scouts);
            static string Ship(JObject step) => step["ship"] is JValue v && (v.Type == JTokenType.Integer || v.Type == JTokenType.String)
                ? QuestFile.Clean(v.ToString(System.Globalization.CultureInfo.InvariantCulture)) : "";
            Assert.IsTrue(flagship.Select(Ship).Any(ship => ship.Length > 0 && scouts.All(s => Ship(s) != ship)),
                "the final wave must spawn a ship distinct from the scouts");
            var weak = new List<int>(); var strong = new List<int>(); var boss = new List<int>(); var healed = new List<int>();
            var run = Run("wait 3600");
            for (int wave = 1; wave <= 5; wave++)
            {
                Wave(run, wave);
                if (Probe(run, (string)first["condition"]) != 0) weak.Add(wave);
                else if (Probe(run, (string)middle["condition"]) != 0) strong.Add(wave);
                else boss.Add(wave);
                if (Probe(run, (string)repair["condition"]) != 0) healed.Add(wave);
            }
            CollectionAssert.AreEqual(new[] { 1, 2 }, weak, "the first two waves are scouts");
            CollectionAssert.AreEqual(new[] { 3, 4 }, strong, "two stronger waves before the flagship");
            CollectionAssert.AreEqual(new[] { 5 }, boss, "one flagship in the final wave");
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, healed, "repairs between all five waves");
        }
    }
}
