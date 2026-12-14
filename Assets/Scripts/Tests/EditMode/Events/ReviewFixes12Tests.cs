using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GoF2Remake.Events;
using GoF2Remake.Multiplayer;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using U = GoF2Remake.Tests.EventsTestUtil;

namespace GoF2Remake.Tests
{
    public class ReviewFixes12Tests : SandboxTest
    {
        static JObject Import(string script) => QuestFile.FromScript(script, "Test", new List<string>());

        static string Write(JObject quest)
        {
            var problems = new List<string>();
            var script = QuestFile.Compile(quest, problems);
            Assert.IsEmpty(problems, string.Join("\n", problems));
            return script;
        }

        [Test]
        public void QuotedKeywordsAndNumberedShips()
        {
            Assert.IsTrue(EventCutscene.TryParseShot("ship \"Loop\"", out var shot, out var error), error);
            Assert.AreEqual("Loop", shot.from.name);
            Assert.IsFalse(EventCutscene.TryParseShot("ship loop", out _, out _));
            Assert.IsTrue(EventCutscene.Numbered("Ace 12", "ace"));
            Assert.IsFalse(EventCutscene.Numbered("Ace Hunter", "Ace"));
            Assert.IsFalse(EventCutscene.Numbered("Ace 1a", "Ace"));
        }

        [Test]
        public void CuesKeepNamesAndRejectIgnoredFireOptions()
        {
            string cue = MovieCueWords.WithNpcTarget("npc Alpha attack player", "Red Wing");
            Assert.IsTrue(EventShipOrders.TryParse(cue.Substring(4), out var p, out var error), error);
            Assert.AreEqual("Red Wing", p.other.name);
            cue = MovieCueWords.WithNpcShip(cue, "Sky Hold");
            Assert.AreEqual("Red Wing", MovieCueWords.NpcTarget(cue));
            Assert.AreEqual("Sky Hold", MovieCueWords.NpcShip(cue));
            cue = MovieCueWords.WithNpcShip("npc Alpha hold", "Sky Hold");
            Assert.IsTrue(EventShipOrders.TryParse(cue.Substring(4), out p, out error), error);
            Assert.AreEqual("Sky Hold", p.ship);
            Assert.IsFalse(EventShipOrders.TryParse("player fire 1", out _, out _));
            Assert.IsFalse(EventShipOrders.TryParse("player fire at ship Ace", out _, out _));
            Assert.IsTrue(EventShipOrders.TryParse("player fire for 1", out _, out _));
        }

        [Test]
        public void SessionResetClearsEventOverrides()
        {
            EventFlight.Apply(1);
            EventRules.Apply(EventRules.Docking);
            EventRespawn.Apply("78||0|5");
            EventRules.ResetSession();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            Assert.AreEqual(-1, typeof(EventFlight).GetField("style", flags).GetValue(null));
            Assert.AreEqual(-1, typeof(EventRespawn).GetField("station", flags).GetValue(null));
            Assert.AreEqual(0, typeof(EventRules).GetField("flags", flags).GetValue(null));
        }

        [Test]
        public void UnknownTriggerIsAProblem()
        {
            var graph = U.WithStart();
            U.Node(graph, "on", "EventOnNode", ("Trigger", "14"));
            var problems = new List<EventGraphScript.Problem>();
            EventGraphScript.Compile(graph, problems);
            Assert.IsTrue(U.Errors(problems).Any(p => p.nodeId == "on" && p.message.Contains("trigger")));
        }

        [Test]
        public void DynamicWeightIsReadOnce()
        {
            var g = U.WithStart();
            U.Node(g, "branch", "EventRandomBranchNode", ("Weight 2", "1"));
            U.Node(g, "weight", "EventRandomNode", ("Min", "2"), ("Max", "7"));
            U.Wire(g, "start", "Next", "branch", "In");
            U.Wire(g, "weight", "Out", "branch", "Weight 1");
            for (int i = 1; i <= 2; i++)
            {
                U.Node(g, "w" + i, "EventWaitNode", ("Seconds", "1"));
                U.Wire(g, "branch", "Option " + i, "w" + i, "In");
            }
            Assert.AreEqual(1, Regex.Matches(EventGraphScript.Compile(g), @"random\(2, 7\)").Count);
        }

        [Test]
        public void SharedMathNodesHaveExpansionLimits()
        {
            var g = U.WithStart();
            U.Node(g, "wait", "EventWaitNode");
            U.Wire(g, "start", "Next", "wait", "In");
            var quest = new JObject();
            for (int i = 0; i < 25; i++)
            {
                string id = "m" + i, previous = "m" + (i - 1);
                U.Node(g, id, "EventMathNode", ("Op", "0"), ("A", "1"), ("B", "1"));
                var value = new JObject { ["type"] = "math", ["id"] = id };
                QuestGraph.Values(quest).Add(value);
                if (i == 0) continue;
                foreach (string port in new[] { "A", "B" })
                {
                    U.Wire(g, previous, "Out", id, port);
                    value[port.ToLowerInvariant()] = new JObject { ["$value"] = previous };
                }
            }
            U.Wire(g, "m24", "Out", "wait", "Seconds");
            var errors = new List<EventGraphScript.Problem>();
            EventGraphScript.Compile(g, errors);
            Assert.IsTrue(U.Errors(errors).Any(p => p.message.Contains("expand")));
            var notes = new List<string>();
            QuestGraph.Resolve(quest, "m24", notes.Add);
            Assert.IsTrue(notes.Any(n => n.Contains("expand")));
        }

        [Test]
        public void ExpressionsBoundRecursionAndIncludeMaxValue()
        {
            Assert.IsFalse(EventRunner.Condition(new string('(', 10000) + "1" + new string(')', 10000), out var error));
            StringAssert.Contains("deeply", error);
            Assert.IsFalse(EventRunner.Condition(new string('-', 10000) + "1", out _));
            Assert.IsTrue(EventRunner.Number("random(2147483647,2147483647)", out double result, out error), error);
            Assert.AreEqual((double)int.MaxValue, result);
        }

        [Test]
        public void ExplicitPilotRespectsScope()
        {
            var old = NetCommands.Scope;
            try
            {
                NetCommands.Scope = p => false;
                Assert.IsEmpty(NetCommands.FindTargets("#0", null, out _, out var error));
                Assert.AreEqual(NetCommands.NobodyMatches, error);
            }
            finally { NetCommands.Scope = old; }
        }

        [Test]
        public void NamedQuestionRecipientsSurviveImport()
        {
            var step = Import("ask Bob 5 | Q | Yes | No\nend")["steps"][0];
            Assert.AreEqual("Bob", (string)step["who"]);
            Assert.AreEqual(5, (int)step["seconds"]);
        }

        [Test]
        public void RepeatCountersArePrivate()
        {
            var compile = typeof(EventRunner).GetMethod("Compile", BindingFlags.Static | BindingFlags.NonPublic);
            object[] args = { "repeat 3 as i\nrepeat 2 as i\nend\nend", null };
            var steps = (IList)compile.Invoke(null, args);
            Assert.IsNotNull(steps);
            string First(int n) => (string)steps[n].GetType().GetField("a").GetValue(steps[n]);
            Assert.AreEqual("i", First(2));
            Assert.AreEqual("_r0 < _n0", First(3));
            Assert.AreEqual("_r1 < _n1", First(9));
            Assert.IsFalse(QuestFile.IsName("_N0"));
            Assert.IsFalse(QuestFile.IsName("_r1"));
            Assert.IsNotNull(EventRunner.Check("repeat 3 as _n0\nend"));
            Assert.IsNotNull(EventRunner.Check("set _r0 = 3"));
            Assert.IsNotNull(EventRunner.Check("set _R0 = 3"));
            Assert.IsNotNull(EventRunner.Check("param _N0 = 3"));
        }

        [Test]
        public void ObjectTimesAndMissingAttachments()
        {
            var movie = new MovieTimeline();
            var track = new MovieObjectTrack();
            movie.tracks.Add(track);
            track.keys.Add(new MovieCameraKey { time = -1048576f });
            track.speeds.Add(new MovieSpeedKey { time = -1, speed = 4, ramp = 0 });
            track.turns.Add(new MovieTurnKey { time = -1 });
            var loaded = MovieTimeline.FromJson(movie.ToJson()).tracks[0];
            Assert.AreEqual(0f, loaded.keys[0].time);
            Assert.AreEqual(0f, loaded.speeds[0].time);
            Assert.AreEqual(0f, loaded.turns[0].time);
            loaded.keys[0].time = 1000f;
            Assert.AreEqual(1400.4f, MovieTimeline.PathTime(loaded, 1100.1f), .01f);
            var key = new MovieCameraKey { attach = "Gone", position = Vector3.right };
            MovieTimeline.Attach(key, "New", new Pose(Vector3.up, Quaternion.identity), _ => null);
            Assert.AreEqual("Gone", key.attach);
            Assert.AreEqual(Vector3.right, key.position);
        }

        [Test]
        public void InvalidStepAndHalfWeights()
        {
            var problems = new List<string>();
            QuestFile.Compile("{'format':'gof2mission','kind':'event','steps':[{'type':{}}]}", problems);
            Assert.IsTrue(problems.Any(p => p.Contains("unknown step")));
            var script = Write(JObject.Parse(@"{'format':'gof2mission','kind':'event','variables':[{'name':'_qr1'}],
                'steps':[{'type':'random','branches':[{'weight':0.5},{'weight':0.5}]}]}"));
            var draw = Regex.Match(script, @"set _qr2 = random\(1, (\d+)\)");
            Assert.IsTrue(draw.Success, script);
            int total = int.Parse(draw.Groups[1].Value);
            StringAssert.Contains("if _qr2 <= " + total / 2, script);
        }

        [Test]
        public void MissionMetadataSurvivesImport()
        {
            var q = Import("mission kind encounter\nmission title T\nmission where docked\nmission weight 3\nwait 1");
            Assert.AreEqual("encounter", (string)q["kind"]);
            Assert.AreEqual("docked", (string)q["where"]);
            Assert.AreEqual(3, (int)q["weight"]);
            Assert.AreEqual("event", (string)Import("mission kind event\nmission title T")["kind"]);
            var m = Import("mission kind mission\nmission title T\nmission contact rook\nmission replevel 2\nmission difficulty 3");
            Assert.AreEqual("rook", (string)m["contact"]);
            Assert.AreEqual(2, (int)m["repLevel"]);
            Assert.AreEqual(3, (int)m["difficulty"]);
        }

        [Test]
        public void SetSyntaxAndCanvasMarkers()
        {
            var q = QuestFile.FromScript("set a = 1\nset a 5 #@n1\nwait 1.0000000001", "T", new List<string>(),
                new Dictionary<string, (float, float)> { ["n1"] = (10, 20) });
            var step = (JObject)q["steps"][0];
            Assert.AreEqual("set", (string)step["type"]);
            Assert.AreEqual("a", (string)step["variable"]);
            Assert.AreEqual("5", (string)step["value"]);
            Assert.IsTrue(QuestGraph.HasPos(step));
            Assert.Greater((double)q["steps"][1]["seconds"], 1d);
        }

        [Test]
        public void ImportPreservesExpressionsAndSelectors()
        {
            var steps = Import("on near 1 0 0 0 {100 + 50}\nend\nask @a[orbit=Var Hastra] {10 + 5} | Q | Yes | No\nend\nreward @a {10 + 5}")["steps"];
            Assert.AreEqual(1, (int)steps[0]["station"]);
            Assert.AreEqual("100 + 50", (string)steps[0]["radius"]);
            Assert.AreEqual("@a[orbit=Var Hastra]", (string)steps[1]["who"]);
            Assert.AreEqual("10 + 5", (string)steps[1]["seconds"]);
            Assert.AreEqual("10 + 5", (string)steps[2]["credits"]);
            Assert.IsNull(steps[2]["items"]);
        }

        [Test]
        public void ImportedCommandsKeepTheirMeaning()
        {
            var steps = Import("objective Stay here\nscoreboard ON Scores\nreward @a iron 999999999999\nspawn @a type pirate_boss hull 2\ndialog @a player: Hi")["steps"];
            Assert.AreEqual("command", (string)steps[0]["type"]);
            Assert.IsTrue((bool)steps[1]["show"]);
            Assert.AreEqual("command", (string)steps[2]["type"]);
            Assert.AreEqual("spawntype", (string)steps[3]["type"]);
            Assert.AreEqual(2, (int)steps[3]["hull"]);
            Assert.AreEqual("Hi", (string)steps[4]["pages"][0]["text"]);
            var notes = new List<string>();
            QuestFile.FromScript("ask @a 5 | Q | A | B\nanswer -1\nend", "T", notes);
            Assert.IsTrue(notes.Any(n => n.Contains("no answer")));
        }

        [Test]
        public void RejectedConnectionsPreserveChain()
        {
            var q = JObject.Parse(@"{'format':'gof2mission','steps':[{'type':'if','then':[]},{'type':'ask','answers':[]}],
                'loose':[[{'type':'wait'},{'type':'checkpoint'}]]}");
            string before = q.ToString();
            var to = (JObject)q["loose"][0][0];
            Assert.IsFalse(QuestGraph.Connect(q, (JObject)q["steps"][0], "then", to));
            Assert.IsFalse(QuestGraph.Connect(q, (JObject)q["steps"][1], "answer:9", to));
            Assert.AreEqual(before, q.ToString());
        }

        [Test]
        public void StationAndShipTokensRoundTrip()
        {
            var script = Write(JObject.Parse(@"{'format':'gof2mission','kind':'event','values':[{'id':'v','type':'orbit','station':'Var Hastra'}],
                'steps':[{'type':'goto','station':{'$value':'v'}},{'type':'shipgoto','ship':'Sky Hold','to':'0 0 0','radius':0}]}"));
            StringAssert.Contains("docked(Var Hastra)", script);
            StringAssert.Contains("\"Sky Hold\" goto", script);
            StringAssert.DoesNotContain("radius 0", script);
        }
    }
}
