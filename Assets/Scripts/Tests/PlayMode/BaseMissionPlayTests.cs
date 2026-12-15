// BaseMissionPlayTests.cs
// The remake's own bar missions played in single player (docs/notes/multiplayer-progression.md "Squad missions"): taken
// at a station (EventRunner.StartMission with a lasting record, as the lounge's Okay does), their ships spawned where the
// steps say, fought through with the waves' kills, and completed with the reward paid. Game time runs 3x to keep it short.

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class BaseMissionPlayTests : PlayModeTest
    {
        [TearDown]
        public void NormalTime() => Time.timeScale = 1f;

        static string Start(string name, int station)
        {
            var record = new GraphQuestState { name = name, kind = GraphQuestState.KindMission, title = name, station = station, offer = "" };
            Session.GraphQuests.Add(record);
            return EventRunner.StartMission(name, new HashSet<ulong> { 0 }, station, LocalPilot.Instance, record);
        }

        static bool Running(string name) => Session.GraphQuests.Any(q => q.name == name);

        /// <summary>Destroys the living ships whose lock-plate name starts with one of 'names'; how many.</summary>
        static int Destroy(params string[] names)
        {
            var traffic = Object.FindAnyObjectByType<Traffic>();
            if (traffic == null) return 0;
            int n = 0;
            foreach (var s in traffic.Ships.ToArray())
            {
                if (s == null || s.Target == null || !s.Target.Alive || s.Spec == null || s.Spec.eventTag == 0) continue;
                string label = s.Target.displayName ?? "";
                if (!names.Any(x => label.StartsWith(x))) continue;
                s.Target.Damage(1e9f);
                n++;
            }
            return n;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator SiegeBreakersIsFoughtToTheEndSolo()
        {
            FreePlayAt(70);
            yield return Load("Station");
            long credits = Session.Credits;
            Assert.IsNull(Start("siege_breakers", 70));
            yield return Run(2f);
            Assert.IsTrue(Running("siege_breakers"));
            StringAssert.Contains("Launch", EventRunner.LocalMissionObjective);
            Find<StationLevel>().Launch();
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().Player != null && Find<SpaceLevel>().LaunchCameraOver, 60f, "in the orbit");
            Time.timeScale = 3f;
            int killed = 0;
            float until = Time.realtimeSinceStartup + 240f;
            while (Running("siege_breakers") && Time.realtimeSinceStartup < until)
            {
                killed += Destroy("Siege Wave", "Flagship");
                if (EventRunner.LocalMissionObjective.StartsWith("Dock") && Find<SpaceLevel>() is SpaceLevel level && level.Player != null)
                {
                    Time.timeScale = 1f;
                    level.Dock();
                    yield return WaitFor(() => Find<StationLevel>() != null, 30f, "docked for the pay");
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }
            Time.timeScale = 1f;
            Assert.IsFalse(Running("siege_breakers"), "completed (objective: " + EventRunner.LocalMissionObjective + ")");
            Assert.GreaterOrEqual(killed, 5 * 3, "five waves and the flagship were spawned and fought");
            Assert.GreaterOrEqual(Session.Credits, credits + 75000, "the reward paid");
        }

        /// <summary>Every base mission's opening (docked, then 25 s of game time in its first orbit): none of its commands is
        /// refused (an unknown selector, a ship that can't be spawned, a usage line) and the run doesn't stop by itself.</summary>
        [UnityTest, Timeout(3600000)]
        public IEnumerator EveryMissionOpensWithoutAnError()
        {
            var problems = new List<string>();
            string current = null;
            void Log(string text, string stack, LogType type)
            {
                if (current == null) return;
                bool mine = text.Contains("event " + current + ":") || text.Contains("Event " + current + ":") || text.Contains("the event " + current + " stopped");
                if (!mine) return;
                string t = text.ToLowerInvariant();
                if (t.Contains("unknown") || t.Contains("couldn't") || t.Contains("usage") || t.Contains("stopped") || t.Contains("only in flight") || t.Contains("no ship") || t.Contains("not found"))
                    problems.Add(current + ": " + text);
            }
            Application.logMessageReceived += Log;
            bool god = Cheats.GodMode;
            try
            {
                // Daily coverage samples 15 of the 131 bar missions. Audit batches can explicitly select the whole
                // catalog below; encounter graphs have their own scene-appropriate fixture.
                int day = (int)(System.DateTime.UtcNow - new System.DateTime(2026, 1, 1)).TotalDays;
                var graphs = EventRunner.MissionGraphs();
                // The base inventory also contains encounter/quest graphs; they are not docked bar missions.
                var sample = graphs.Where(m => !m.builtIn && Modding.BaseContentSource.Missions.Contains(m.name))
                    .Select(m => m.name).OrderBy(n => Data.Contacts.StableHash(n + day)).Take(15).ToList();
                // GOF2_MISSION_SAMPLE="a,b": those missions instead (new ones checked at once, set in the Editor's process)
                string only = System.Environment.GetEnvironmentVariable("GOF2_MISSION_SAMPLE");
                if (!string.IsNullOrWhiteSpace(only)) sample = only.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
                Assert.IsNotEmpty(sample, "missions to check");
                foreach (string name in sample)
                {
                    var info = EventRunner.MissionGraphs().Find(m => m.name == name);
                    Assert.IsNotNull(info, name + ": a mission graph");
                    Assert.IsFalse(info.builtIn, name + ": offered in single player too");
                    int station = info.stations.Count > 0 ? info.stations[0] : 70;
                    FreePlayAt(station);
                    Session.CampaignMission = 40;
                    yield return Load("Station");
                    Cheats.GodMode = true;
                    current = name;
                    Assert.IsNull(Start(name, station), name);
                    yield return Run(3f);
                    if (Find<StationLevel>() is StationLevel dock) dock.Launch();
                    yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().Player != null, 60f, name + ": in space");
                    Time.timeScale = 3f;
                    yield return new WaitForSecondsRealtime(9f);
                    Time.timeScale = 1f;
                    if (!Running(name) && !problems.Any(p => p.StartsWith(name))) problems.Add(name + ": ended by itself at once");
                    EventRunner.AbandonLocalMission();
                    current = null;
                    yield return Run(1f);
                }
            }
            finally
            {
                Application.logMessageReceived -= Log;
                Cheats.GodMode = god;
                Time.timeScale = 1f;
            }
            CollectionAssert.IsEmpty(problems, string.Join("\n", problems));
        }

        [UnityTest]
        public IEnumerator TheLongHaulsConvoyFliesItsRoute()
        {
            FreePlayAt(78);
            yield return Load("Station");
            Assert.IsNull(Start("convoy_long_haul", 78));
            yield return Run(2f);
            Find<StationLevel>().Launch();
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().Player != null && Find<SpaceLevel>().LaunchCameraOver, 60f, "in the orbit");
            var traffic = Find<Traffic>();
            yield return WaitFor(() => traffic.Ships.Count(s => s != null && s.Target != null && s.Target.Alive && (s.Target.displayName ?? "").StartsWith("Convoy")) == 2, 20f, "the two convoy freighters");
            var convoy = traffic.Ships.First(s => s != null && (s.Target.displayName ?? "").StartsWith("Convoy"));
            Vector3 from = convoy.transform.position;
            Time.timeScale = 3f;
            yield return new WaitForSecondsRealtime(8f);
            Time.timeScale = 1f;
            Assert.Greater((convoy.transform.position - from).magnitude, 50f, "the convoy is under way");
            Assert.IsTrue(Running("convoy_long_haul"));
            StringAssert.Contains("convoy", EventRunner.LocalMissionObjective.ToLowerInvariant());
        }
    }
}
