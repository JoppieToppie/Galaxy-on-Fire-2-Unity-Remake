// RandomEventsFlightTests.cs
// Every random event (Data.RandomEvents, docs/notes/random-events.md) in a real orbit through the Debug page's spawn
// (DebugSpawner.SpawnRandomEvent): called at once (the HUD marker), its fighters neutral while the player is away, turned
// on the player once the player flies into it, and won (pay) once its fighters are down or its hold is over. Any error
// the game logs on the way fails it (PlayModeTest).

using System.Collections;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    [Category("Smoke")]
    public class RandomEventsFlightTests : PlayModeTest
    {
        static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [TearDown]
        public void RollsBack() { RandomEvents.Rolls = true; RandomEvents.Clear(); }

        static bool Fights(NpcShip s) => s.Spec.eventSide == RandomEvents.Hostile || s.Spec.eventSide == RandomEvents.Boss;
        static bool Up(NpcShip s) => s != null && !s.Gone && s.Target != null && s.Target.Alive;

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator EveryKindRunsToAWin()
        {
            RandomEvents.Rolls = false;   // the orbit's own roll stays out
            FreePlayAt(Db.Stations.First(s => s.system == 19).index);
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver && Find<SpaceLevel>().Navigation != null, 60f, "the orbit");
            var level = Find<SpaceLevel>();
            var traffic = level.Traffic;
            var over = typeof(Traffic).GetField("rOver", Private);
            var ms = typeof(Traffic).GetField("rMs", Private);
            var joinMs = typeof(Traffic).GetField("rJoinMs", Private);

            foreach (var kind in RandomEvents.All)
            {
                var home = level.Player.transform.position;
                string said = DebugSpawner.SpawnRandomEvent(level, kind.id);
                var mine = traffic.Ships.Where(s => s.Spec.randomEvent == kind.id && s.Spec.eventTag == 0 && Up(s)).ToList();
                Assert.IsNotEmpty(mine, $"{kind.key}: no ships ({said})");
                Assert.IsTrue(level.Navigation.Targets.Any(t => t.kind == Navigation.Kind.Marker && t.name == "⚔ " + RandomEvents.Title(kind)), $"{kind.key}: no marker");
                Assert.IsFalse((bool)over.GetValue(traffic), $"{kind.key}: over at once");

                yield return Run(1.5f);
                foreach (var s in mine.Where(s => Up(s) && Fights(s)))
                    Assert.IsTrue(s.alwaysNeutral && !s.alwaysEnemy, $"{kind.key}: a fighter hostile before joining");

                // Join: into its middle.
                var centre = Vector3.zero;
                foreach (var s in mine) centre += s.transform.position;
                centre /= mine.Count;
                level.Player.transform.position = centre + Vector3.up * 300f;
                yield return Run(1.5f);
                if (kind.key == "ghost")
                {
                    Assert.IsFalse(traffic.Ships.Any(s => s.Spec.randomEvent == kind.id && Up(s) && Fights(s)), "ghost: an ambush before the hack");
                    mine.First(s => s.Spec.eventSide == RandomEvents.Trigger).DockingType = 0;   // hacked
                    yield return Run(1.5f);
                }
                foreach (var s in traffic.Ships.Where(s => s.Spec.randomEvent == kind.id && Up(s) && Fights(s)))
                    Assert.IsTrue(!s.alwaysNeutral && s.alwaysEnemy, $"{kind.key}: a fighter still neutral after joining");

                long credits = Session.Credits;
                if (kind.holdSeconds > 0f && !kind.escape)
                    joinMs.SetValue(traffic, (float)ms.GetValue(traffic) - kind.holdSeconds * 1000f);   // the hold over
                // Its fighters (and the waves after them) down, as the player's kills.
                float end = Time.realtimeSinceStartup + 30f;
                while (!(bool)over.GetValue(traffic))
                {
                    Assert.Less(Time.realtimeSinceStartup, end, $"{kind.key}: not over");
                    foreach (var s in traffic.Ships.ToArray())
                        if (s.Spec.randomEvent == kind.id && Up(s) && Fights(s))
                            s.Target.Damage(99999999f, false, Vector3.forward);
                    yield return Run(0.6f);
                }
                Assert.Greater(Session.Credits, credits, $"{kind.key}: not paid");
                Debug.Log($"RandomEventsFlightTests: {kind.key} won, {Session.Credits - credits} Cr");

                // Clear the field for the next one.
                foreach (var s in traffic.Ships.ToArray()) if (s.Spec.randomEvent != 0 && !s.Gone) s.Vanish();
                level.Player.transform.position = home;
                yield return Run(0.5f);
            }
        }
    }
}
