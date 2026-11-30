// StartKitsTests.cs
// Feature: docs/notes/multiplayer.md "Start picker" (Data.StartKits): every start worth StartKits.Worth (ship price + items
// at their minimum price + credits, NetAudit's measure), each kit fitting its ship's slots, a race's start in its own
// bottom ship (the Vossk's in a non-Vossk hull below the H'Soc) at the stations of its safest systems (never Loma or Shima) with +25 toward it on its axis, Freelancer at a
// Secure system's station and neutral. Expected values: the systems table (security 3 = the Terran Wolf-Reiser, Magnetar,
// Augmenta, Beidan; the Vossk's best is 2, the Midorians' 0) and Shop.ShipRace.

using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class StartKitsTests : SandboxTest
    {
        Database db;

        [SetUp]
        public void CompletedWorld()
        {
            Session.Economy = Economy.Android;   // the sessions' economy (NetGame.PrepareSession)
            Session.UseCompletedWorld();
            db = Database.Load();
        }

        [Test]
        public void EveryStartIsWorthTheSameAndFitsItsShip([Values(StartKits.Freelancer, 0, 1, 2, 3)] int race)
        {
            for (int seed = 0; seed < 40; seed++)
            {
                var kit = StartKits.Make(race, new System.Random(seed));
                var ship = db.Ship(kit.ship);
                Assert.IsNotNull(ship);
                if (race == 1) Assert.AreNotEqual(1, Shop.ShipRace[kit.ship], "the Vossk in a non-Vossk hull, below the H'Soc");
                else if (race >= 0) Assert.AreEqual(race, Shop.ShipRace[kit.ship], "the race's own ship");
                Assert.Less(ship.price, db.Ship(9).price, "below the Vossk's cheapest, the H'Soc");
                long value = StartKits.Value(db, kit);
                Assert.Greater(value, 0);
                Assert.Greater(StartKits.Worth - value, 0, "some credits left over");
                int Count(string type) => kit.gear.Where(g => db.Item(g.item).type == type).Count();
                Assert.LessOrEqual(Count("primary"), ship.slots.primary, ship.name);
                Assert.LessOrEqual(Count("secondary"), ship.slots.secondary, ship.name);
                Assert.LessOrEqual(Count("equipment"), ship.slots.equipment, ship.name);
                Assert.AreEqual(0, Count("turret"));
            }
        }

        [Test]
        public void RacesStartAtTheirSafestStations([Values(0, 1, 2, 3)] int race)
        {
            var stations = StartKits.Stations(db, race);
            Assert.IsNotEmpty(stations);
            int best = db.Systems.Where(s => s.raceId == race && s.index != GalaxyMap.LomaSystem && s.index != GalaxyMap.ShimaSystem)
                                 .Max(s => s.securityLevel);
            Assert.AreEqual(new[] { 3, 2, 2, 0 }[race], best);
            foreach (int st in stations)
            {
                var sys = db.Systems.Find(s => s.stations.Contains(st));
                Assert.AreEqual(race, sys.raceId, sys.name);
                Assert.AreEqual(best, sys.securityLevel, sys.name);
                Assert.AreNotEqual(GalaxyMap.LomaSystem, sys.index);
                Assert.AreNotEqual(KaamoClub.Station, st);
            }
        }

        [Test]
        public void FreelancerStartsAtASecureStation()
        {
            var stations = StartKits.Stations(db, StartKits.Freelancer);
            Assert.IsNotEmpty(stations);
            foreach (int st in stations) Assert.AreEqual(3, db.Systems.Find(s => s.stations.Contains(st)).securityLevel);
        }

        [Test]
        public void ApplySetsShipCreditsStationAndFavour()
        {
            StartKits.Apply(db, 1, new System.Random(7));   // Vossk
            Assert.AreEqual(StartKits.ShipOf(1), Session.ShipIndex);
            Assert.AreEqual(StartKits.Worth, Session.Credits + StartKits.Value(db, new StartKits.Kit { ship = Session.ShipIndex, gear = Session.Equipment }));
            CollectionAssert.Contains(StartKits.Stations(db, 1), Session.StationIndex);
            Assert.AreEqual(25, Standing.Toward(1));
            Assert.AreEqual(-25, Standing.Toward(0), "its rival on the axis");
            Assert.AreEqual(0, Standing.Toward(2));

            StartKits.Apply(db, StartKits.Freelancer, new System.Random(7));
            for (int r = 0; r < 4; r++) Assert.AreEqual(0, Standing.Toward(r), "neutral");
            CollectionAssert.Contains(StartKits.Stations(db, StartKits.Freelancer), Session.StationIndex);
        }
    }
}
