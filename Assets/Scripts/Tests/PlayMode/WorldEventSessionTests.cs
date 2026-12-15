// WorldEventSessionTests.cs
// A hosted session's world director and career (docs/notes/multiplayer-progression.md): the server publishes the world
// (NetWorld -> NetState's world -> NetWorldClient); the station window's Career / World / Pilots tabs build; a world event
// started by /world start ... now runs in the host's orbit, whose authority builds the battle (NetOrbitWorld: the enemies
// and the allies, by their batch tags); destroying its enemies wins it (the server counts the proxies' kills), and the
// reward reaches the pilot's career (renown, merits).

using System;
using System.Collections;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    [Category("Smoke")]
    public class WorldEventSessionTests : PlayModeTest
    {
        string savedName;
        bool hadName;

        [SetUp]
        public void LocalHostSettings()
        {
            hadName = PlayerPrefs.HasKey("mp_name");
            savedName = PlayerPrefs.GetString("mp_name", "");
            PlayerPrefs.SetString("mp_name", "Tester");
        }

        [TearDown]
        public void RestoreSettings()
        {
            if (hadName) PlayerPrefs.SetString("mp_name", savedName);
            else PlayerPrefs.DeleteKey("mp_name");
            if (NetGame.Active) NetGame.ShutdownNow();
        }

        [UnityTest]
        public IEnumerator AWorldEventIsFoughtAndPaid()
        {
            yield return Load("MainMenu");
            Assert.IsTrue(NetGame.CanHost(), "the port is free");
            Assert.IsTrue(NetGame.StartHost(), NetGame.Status);
            yield return WaitFor(() => Find<StationLevel>() != null, 60f, "docked at the session's station");
            Assert.IsTrue(NetWorld.Active, "the world director runs on the host");
            yield return WaitFor(() => NetWorldClient.State != null, 10f, "the world published");

            // The station window's new tabs build without an error.
            var window = Find<GoF2Remake.UI.MultiplayerWindow>();
            Assert.IsNotNull(window, "the station's multiplayer window");
            var tabType = typeof(GoF2Remake.UI.MultiplayerWindow).GetNestedType("Tab", System.Reflection.BindingFlags.NonPublic);
            Invoke(window, "Open");
            foreach (string t in new[] { "Career", "World", "Pilots" })
            {
                Invoke(window, "SelectTab", Enum.Parse(tabType, t));
                yield return null;
            }
            Invoke(window, "Close");

            // A short battle of our own: two enemies, one ally.
            Assert.IsTrue(WorldDefs.Add("{\"events\":[{\"key\":\"test_skirmish\",\"title\":\"Test Skirmish\",\"race\":8,\"budget\":2,\"budgetPerPlayer\":0,"
                                        + "\"alive\":2,\"alivePerPlayer\":0,\"maxAlive\":2,\"allyRace\":0,\"allies\":1,\"minutes\":5,\"weight\":0,"
                                        + "\"credits\":1000,\"creditsPerPoint\":100,\"renown\":50,\"renownPerPoint\":10,\"tokens\":2}]}", "test"));
            Find<StationLevel>().Launch();
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().Player != null, 60f, "the shared orbit");
            yield return Run(3f);
            var level = Find<SpaceLevel>();
            int station = NetPlayer.Local.Station;
            string answer = NetCommands.RunOnServer("world", $"start test_skirmish {station} now", null);
            StringAssert.Contains("Test Skirmish", answer);
            yield return WaitFor(() => NetWorldClient.RunningAt(station) != null, 20f, "the battle begins");
            var e = NetWorldClient.RunningAt(station);
            yield return WaitFor(() => level.Traffic.Ships.Any(s => s != null && s.Spec != null && s.Spec.eventTag == e.EnemyTag), 15f, "the authority builds the enemies");
            Assert.IsTrue(level.Traffic.Ships.Any(s => s != null && s.Spec != null && s.Spec.eventTag == e.AllyTag), "and the allies");
            Assert.IsTrue(level.Traffic.Ships.Where(s => s != null && s.Spec != null && s.Spec.eventTag == e.EnemyTag).All(s => s.Spec.alwaysEnemy));

            long renown = Career.State.renown;
            int tokens = Career.State.tokens;
            float until = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < until)
            {
                var now = NetWorldClient.State?.events.FirstOrDefault(x => x.id == e.id);
                if (now != null && now.Over) break;
                foreach (var s in level.Traffic.Ships.ToArray())
                    if (s != null && s.Spec != null && s.Spec.eventTag == e.EnemyTag && s.Target != null && s.Target.Alive) s.Target.Damage(1e9f);
                yield return Run(0.5f);
            }
            var over = NetWorldClient.State.events.FirstOrDefault(x => x.id == e.id);
            Assert.IsNotNull(over, "the ended battle stays listed a while");
            Assert.AreEqual(2, over.state, "won");
            yield return WaitFor(() => Career.State.tokens > tokens, 10f, "the reward reaches the career");
            Assert.Greater(Career.State.renown, renown, "renown: the kills and the reward");
            Assert.Greater(NetWorldClient.RenownBonus, 0f, "a win's server-wide bonus");

            NetGame.ShutdownNow();
            yield return Run(1f);
            Assert.IsFalse(NetSession.Active, "the session ended");
        }

        /// <summary>Faction bounties (NetWorldBounties): a host at Terran standing -100 destroys ten Terran ships (a battle of
        /// our own); the server counts them through the proxies, posts a Terran bounty and publishes it; the rule off lifts it.</summary>
        [UnityTest]
        public IEnumerator ARacePostsABountyOnAPilotWhoDestroysItsShips()
        {
            yield return Load("MainMenu");
            Assert.IsTrue(NetGame.StartHost(), NetGame.Status);
            yield return WaitFor(() => Find<StationLevel>() != null, 60f, "docked at the session's station");
            Assert.IsTrue(Settings.FactionBounties, "the rule is on by default");
            Assert.IsTrue(WorldDefs.Add("{\"events\":[{\"key\":\"test_terrans\",\"title\":\"Test Patrol\",\"race\":0,\"budget\":10,\"budgetPerPlayer\":0,"
                                        + "\"alive\":10,\"alivePerPlayer\":0,\"maxAlive\":10,\"allies\":0,\"minutes\":5,\"weight\":0}]}", "test"));
            Find<StationLevel>().Launch();
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().Player != null, 60f, "the shared orbit");
            yield return Run(3f);
            var level = Find<SpaceLevel>();
            int station = NetPlayer.Local.Station;
            string name = NetPlayer.Local.DisplayName;
            StringAssert.Contains("Test Patrol", NetCommands.RunOnServer("world", $"start test_terrans {station} now", null));
            yield return WaitFor(() => NetWorldClient.RunningAt(station) != null, 20f, "the battle begins");
            var e = NetWorldClient.RunningAt(station);

            float until = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < until && NetWorldClient.WantedText(name).Length == 0)
            {
                Session.Standing[0] = -100;   // the Terrans' enemy (synced to the server by NetPlayer)
                foreach (var s in level.Traffic.Ships.ToArray())
                    if (s != null && s.Spec != null && s.Spec.eventTag == e.EnemyTag && s.Target != null && s.Target.Alive) s.Target.Damage(1e9f);
                yield return Run(0.5f);
            }
            StringAssert.Contains(GoF2Remake.Flight.Standing.RaceName(0), NetWorldClient.WantedText(name), "a Terran bounty on the host, published");
            Assert.AreEqual(1, NetWorldClient.State.wanted.Count);

            NetRules.Set(NetRules.FactionBounties, false);
            yield return WaitFor(() => NetWorldClient.WantedText(name).Length == 0, 5f, "the rule off lifts it");
            NetRules.Set(NetRules.FactionBounties, true);
            NetGame.ShutdownNow();
            yield return Run(1f);
        }
    }
}
