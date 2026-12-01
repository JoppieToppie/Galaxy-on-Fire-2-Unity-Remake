// ConflictZonesTests.cs
// Feature: docs/notes/capital-ships-and-pirates.md "Conflict zones" (ConflictZones, remake-only, part of the option
// "Capital ship enhancements"): the border systems (a jumpgate route between a Terran and a Vossk system), the chances
// (border 20 %, inner 3 %, never Secure / Loma / the special systems), a roll every 15 min of playing time, zones lasting
// 45-90 min or until their battle is decided, off without the rules (Conflict zones, Capital ships) / before step 103 /
// in a session (nothing of it with the Conflict zones rule off: the 3 % roll), the save round trip.
// Expected values: systems.json (V'ikka 3 and Oom'bak 12 Vossk, Buntta 8 and Vulpes 13 Terran on the front; Magnetar 14
// and Augmenta 19 border it but are Secure; Union 11, Pan 1 and K'ontrr 20 inner), the notes' numbers.

using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ConflictZonesTests : NpcTestBase
    {
        static SystemData Sys(int i) => Db.Systems.Find(s => s.index == i);

        void ZonesOn()
        {
            InCompletedWorld(5);
            Settings.CapitalShips = true;
            Settings.ConflictZones = true;
            Session.Conflicts = new List<ConflictZone>();
            Session.ConflictRollAt = 0f;
        }

        [Test]
        public void TheFrontIsWhereTerranAndVosskSystemsMeet()
        {
            foreach (int i in new[] { 3, 8, 12, 13, 14, 19 }) Assert.IsTrue(ConflictZones.Border(Db, Sys(i)), "border " + i);
            foreach (int i in new[] { 1, 5, 7, 11, 16, 20, 21 }) Assert.IsFalse(ConflictZones.Border(Db, Sys(i)), "inner " + i);
            foreach (int i in new[] { 3, 8, 12, 13 }) Assert.AreEqual(ConflictZones.BorderChance, ConflictZones.Chance(Db, Sys(i)), "front " + i);
            foreach (int i in new[] { 1, 11, 20 }) Assert.AreEqual(ConflictZones.InnerChance, ConflictZones.Chance(Db, Sys(i)), "inner " + i);
            // Secure (14, 19), Loma (25), the supernova system (27), the loot orbits (32, 33), not Terran / Vossk (15 Mido).
            foreach (int i in new[] { 14, 19, 25, 27, 32, 33, 15 }) Assert.AreEqual(0, ConflictZones.Chance(Db, Sys(i)), "never " + i);
            Assert.Greater(ConflictZones.BorderChance, 4 * ConflictZones.InnerChance);
        }

        [Test]
        public void RollsBreakOutMostlyOnTheFront()
        {
            ZonesOn();
            UnityEngine.Random.InitState(41);
            var started = new Dictionary<int, int>();
            const int n = 3000;
            for (int k = 0; k < n; k++)
            {
                Session.Conflicts.Clear();
                Session.ConflictRollAt = 0f;
                ConflictZones.Tick(Db, 1000f);
                Assert.LessOrEqual(Session.Conflicts.Count, ConflictZones.MaxZones);
                foreach (var z in Session.Conflicts)
                {
                    Assert.Greater(ConflictZones.Chance(Db, Sys(z.system)), 0, "only where battles may break out");
                    Assert.That(z.endsAt - z.startedAt, Is.InRange(ConflictZones.LifeMin, ConflictZones.LifeMax));
                    started[z.system] = started.TryGetValue(z.system, out int c) ? c + 1 : 1;
                }
            }
            double Rate(int sys) => (started.TryGetValue(sys, out int c) ? c : 0) / (double)n;
            Assert.AreEqual(0.20, Rate(12), 0.03, "Oom'bak (front)");
            Assert.AreEqual(0.03, Rate(11), 0.012, "Union (inner)");
            Assert.AreEqual(0, Rate(14), "Magnetar is Secure");
        }

        [Test]
        public void ARollEveryFifteenMinutesAndZonesRunOut()
        {
            ZonesOn();
            Session.ConflictRollAt = 5000f;
            ConflictZones.Tick(Db, 4000f);
            Assert.AreEqual(5000f, Session.ConflictRollAt, "not due yet");
            ConflictZones.Tick(Db, 5000f);
            Assert.AreEqual(5000f + ConflictZones.RollSeconds, Session.ConflictRollAt);
            ConflictZones.Tick(Db, 500000f);   // a long gap: a few rolls, then the next one from now
            Assert.AreEqual(500000f + ConflictZones.RollSeconds, Session.ConflictRollAt);

            Session.Conflicts.Clear();
            Session.ConflictRollAt = 1e9f;
            Session.Conflicts.Add(new ConflictZone { system = 12, startedAt = 100f, endsAt = 200f });
            Assert.IsNotNull(ConflictZones.At(12, 150f));
            Assert.IsNull(ConflictZones.At(12, 200f));
            Assert.IsNull(ConflictZones.At(3, 150f));
            ConflictZones.Tick(Db, 250f);
            Assert.AreEqual(0, Session.Conflicts.Count, "expired zones go");
        }

        [Test]
        public void AWonBattleEndsTheZone()
        {
            ZonesOn();
            Session.ConflictRollAt = 1e9f;
            Session.Conflicts.Add(new ConflictZone { system = 3, startedAt = 0f, endsAt = 1e8f });
            Session.Conflicts.Add(new ConflictZone { system = 13, startedAt = 0f, endsAt = 1e8f });
            ConflictZones.End(3);
            Assert.IsNull(ConflictZones.At(3, 10f));
            Assert.IsNotNull(ConflictZones.At(13, 10f));
        }

        [Test]
        public void OffWithoutTheRuleBeforeStep103OrInASession()
        {
            ZonesOn();
            Session.Conflicts.Add(new ConflictZone { system = 3, startedAt = 0f, endsAt = 1e8f });
            Assert.IsTrue(ConflictZones.Enabled);
            Assert.AreNotEqual("", ConflictZones.InfoLine(3));
            Settings.CapitalShips = false;
            Assert.IsNull(ConflictZones.At(3, 10f));
            Assert.AreEqual("", ConflictZones.InfoLine(3));
            Session.ConflictRollAt = 0f;
            ConflictZones.Tick(Db, 10f);
            Assert.AreEqual(0f, Session.ConflictRollAt, "no rolls while off");
            Settings.CapitalShips = true;
            InFreePlay(5);   // free play outside the finished world
            Assert.IsFalse(ConflictZones.Enabled);
            InCompletedWorld(5);
            var active = NetSession.ActiveProvider;
            NetSession.ActiveProvider = () => true;
            try { Assert.IsFalse(ConflictZones.Enabled, "multiplayer keeps the 3 % roll"); }
            finally { NetSession.ActiveProvider = active; }
        }

        [Test]
        public void NothingOfItWithTheRuleOff()
        {
            // The game must play as without the zones: no rolls, no marks, no zone's battle, End leaves saved zones alone.
            ZonesOn();
            Settings.ConflictZones = false;
            Assert.IsFalse(ConflictZones.Enabled);
            Assert.AreEqual(SavedGameRules.None, SavedGameRules.ConflictZones & ~SavedGameRules.RemakeContent, "one of the remake extras");
            Assert.AreEqual(4096, (int)SavedGameRules.ConflictZones);
            Session.Conflicts.Add(new ConflictZone { system = 12, startedAt = 0f, endsAt = 1e8f });
            Assert.IsNull(ConflictZones.At(12, 10f));
            Assert.AreEqual("", ConflictZones.InfoLine(12));
            ConflictZones.Tick(Db, 10f);
            Assert.AreEqual(0f, Session.ConflictRollAt, "no rolls");
            Assert.AreEqual(1, Session.Conflicts.Count, "a zone saved while it was on waits");
            ConflictZones.End(12);
            Assert.AreEqual(1, Session.Conflicts.Count);
            // Its orbits roll the 3 % like any other (TrafficPlanSpecialsTests.FleetBattlesInThreePercentOfTerranOrbits).
            int oombak = Db.Systems.Find(s => s.index == 12).stations[0];
            int battles = 0;
            Repeat(oombak, 400, 43, list => { if (list.Any(x => x.fleetBattle)) battles++; });
            Assert.Less(battles, 40, "the 3 % roll, not the zone's battle in every orbit");
        }

        [Test]
        public void ZonesSurviveASaveAndLoad()
        {
            ZonesOn();
            Session.StationIndex = 78;
            Session.Conflicts.Add(new ConflictZone { system = 8, startedAt = 30f, endsAt = 4000f });
            Session.ConflictRollAt = 1234f;
            Assert.IsTrue(SaveGame.Save(5));
            Session.ResetNewGame();
            Assert.AreEqual(0, Session.Conflicts.Count);
            Assert.IsTrue(SaveGame.Load(5));
            Assert.AreEqual(1, Session.Conflicts.Count);
            Assert.AreEqual(8, Session.Conflicts[0].system);
            Assert.AreEqual(4000f, Session.Conflicts[0].endsAt);
            Assert.AreEqual(1234f, Session.ConflictRollAt);
        }
    }
}
