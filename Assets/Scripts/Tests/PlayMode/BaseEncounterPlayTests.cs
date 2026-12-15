// Forced opening checks for encounter graphs; audit batches use GOF2_ENCOUNTER_SAMPLE to cover the complete catalog.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.Multiplayer;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class BaseEncounterPlayTests : PlayModeTest
    {
        [UnityTest, Timeout(1800000)]
        public IEnumerator EncounterOpeningsUseValidCommandsInTheirDeclaredPlace()
        {
            int day = (int)(System.DateTime.UtcNow - new System.DateTime(2026, 1, 1)).TotalDays;
            var graphs = EventRunner.EncounterGraphs();
            var sample = graphs.Where(m => Modding.BaseContentSource.Missions.Contains(m.name))
                .OrderBy(m => Contacts.StableHash(m.name + day)).Take(5).Select(m => m.name).ToList();
            string only = System.Environment.GetEnvironmentVariable("GOF2_ENCOUNTER_SAMPLE");
            if (!string.IsNullOrWhiteSpace(only)) sample = only.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
            Assert.IsNotEmpty(sample, "encounters to check");
            var problems = new List<string>();
            string current = null;
            void Log(string text, string stack, LogType type)
            {
                if (current == null || !(text.Contains("event " + current + ":") || text.Contains("Event " + current + ":"))) return;
                string t = text.ToLowerInvariant();
                if (t.Contains("unknown") || t.Contains("couldn't") || t.Contains("usage") || t.Contains("only in flight") || t.Contains("no ship") || t.Contains("not found"))
                    problems.Add(current + ": " + text);
            }
            bool god = Cheats.GodMode;
            int random = Settings.RandomEncounters;
            Application.logMessageReceived += Log;
            try
            {
                Settings.RandomEncounters = 0; // no unrelated random pick during this forced, isolated content check
                foreach (string name in sample)
                {
                    var info = EventRunner.EncounterGraphs().Find(m => m.name == name);
                    Assert.IsNotNull(info, name + ": an encounter graph");
                    int station = info.stations.Count > 0 ? info.stations[0] : 70;
                    FreePlayAt(station);
                    Cheats.GodMode = true;
                    Session.LaunchedFromStation = true;
                    yield return Load(info.where == "docked" ? "Station" : "Space");
                    if (info.where != "docked")
                        yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver, 60f, name + ": orbit ready");
                    current = name;
                    // The production random dispatcher uses this same unsaved StartMission path. Start predicates and
                    // natural selection are tested separately; here each graph's opening runs even if it is a rare pick.
                    Assert.IsNull(EventRunner.StartMission(name, new HashSet<ulong> { 0 }, station, LocalPilot.Instance), name);
                    Time.timeScale = 3f;
                    yield return new WaitForSecondsRealtime(9f);
                    Time.timeScale = 1f;
                    EventRunner.AbandonLocalMission();
                    current = null;
                    yield return null;
                }
            }
            finally
            {
                Application.logMessageReceived -= Log;
                Cheats.GodMode = god;
                Settings.RandomEncounters = random;
                Time.timeScale = 1f;
            }
            CollectionAssert.IsEmpty(problems, string.Join("\n", problems));
        }
    }
}
