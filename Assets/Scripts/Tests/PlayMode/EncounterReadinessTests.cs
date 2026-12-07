using System.Collections;
using System.Linq;
using System.Reflection;
using GoF2Remake.Data;
using GoF2Remake.Events;
using GoF2Remake.Flight;
using GoF2Remake.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GoF2Remake.Tests
{
    public class EncounterReadinessTests : PlayModeTest
    {
        static bool Eligible() => (bool)typeof(EventRunner)
            .GetMethod("FreeForEncounter", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { LocalPilot.Instance });

        [UnityTest]
        public IEnumerator IncidentalEncountersWaitForAQuietMoment([Values(false, true)] bool hacking)
        {
            using var random = new SettingsScope<int>(() => Settings.RandomEncounters, v => Settings.RandomEncounters = v);
            using var god = new SettingsScope<bool>(() => Cheats.GodMode, v => Cheats.GodMode = v);
            FreePlayAt(Db.Stations.First(s => s.system == 19 && s.index != 10).index);
            Settings.RandomEncounters = 0; // drive the actual dispatch eligibility without an unrelated random pick
            Cheats.GodMode = true;
            Session.LaunchedFromStation = true;
            yield return Load("Space");
            yield return WaitFor(() => Find<SpaceLevel>() != null && Find<SpaceLevel>().LaunchCameraOver, 60f, "the quiet orbit");
            var space = Find<SpaceLevel>();
            yield return WaitFor(() => space.Traffic.Ships.Any(s => !s.Gone && !s.Inactive && !s.Asleep
                && s.Target != null && s.Target.Alive && s.Current == NpcShip.State.Fly), 15f, "a settled traffic ship");
            // Security3 still permits random raiders; this control deliberately begins outside combat.
            foreach (var ship in space.Traffic.Ships)
                if (ship.Target != null && ship.Target.hostileToPlayer) ship.Deactivate();
            Assert.IsTrue(Eligible(), "a settled free-flight player remains eligible");
            Assert.AreEqual(1f, Time.timeScale, "this is live gameplay, not the existing paused-game guard");
            if (hacking)
            {
                var docking = space.Docking;
                typeof(ObjectDocking).GetProperty("State").SetValue(docking, ObjectDocking.Phase.Docked);
                typeof(ObjectDocking).GetProperty("Hacking").SetValue(docking, new HackingGame(0, 4));
                try
                {
                    Assert.IsFalse(Eligible(), "an incidental encounter must wait while the player is hacking");
                }
                finally
                {
                    typeof(ObjectDocking).GetProperty("Hacking").SetValue(docking, null);
                    typeof(ObjectDocking).GetProperty("State").SetValue(docking, ObjectDocking.Phase.Idle);
                }
            }
            else
            {
                var npc = space.Traffic.Ships.First(s => !s.Gone && !s.Inactive && !s.Asleep
                    && s.Target != null && s.Target.Alive && s.Current == NpcShip.State.Fly);
                bool hostile = npc.Target.hostileToPlayer;
                try
                {
                    // Change the real traffic target synchronously, before the UI's scanner counter catches up.
                    npc.Target.hostileToPlayer = true;
                    Assert.IsFalse(Eligible(), "an incidental encounter must wait while a live hostile is present");
                }
                finally { npc.Target.hostileToPlayer = hostile; }
            }
            Assert.IsTrue(Eligible(), "clearing the busy state defers the encounter rather than disabling it");
        }
    }
}
