// FacilitiesTests.cs
// Feature: remake-only station facilities (Facilities): built at a station for credits and construction goods, they make
// that station's own product over playing time, up to a storage cap, kept there until collected.
// Expected: stations make different goods, each a stocked commodity / ore / core of the station's tech level or lower,
// never booze or Buskat; building pays back in 10 hours of play, each further tier slower, each further facility dearer;
// nothing is made while building; output stops at the cap; nothing enters the hold until Collect, which takes only what
// fits; a refused purchase takes nothing; the facilities survive the save's JSON.

using System.Collections.Generic;
using GoF2Remake.Data;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class FacilitiesTests : EconomyTest
    {
        /// <summary>A station of this tech level whose facility makes goods (tons in the hold).</summary>
        static StationData Station(Database db, int tech) => db.Stations.Find(s => s.techLevel == tech && Facilities.Offered(db, s.index)
            && db.Item(Facilities.Product(db, s.index)) is ItemData it && it.categoryId >= 22 && it.categoryId <= 24);

        static void Afford(Database db, int station)
        {
            Session.Credits = 100000000;
            Session.Cargo = new List<ItemStack>();
            foreach (var (item, tons) in Facilities.Materials(db, station, Facilities.NextTier(station))) Shop.AddToCargo(item, tons);
        }

        [Test]
        public void StationsMakeDifferentStockedThingsOfTheirTechLevel()
        {
            var db = Db;
            var made = new HashSet<int>();
            int goods = 0, consumables = 0, gear = 0, credits = 0;
            foreach (var st in db.Stations)
            {
                if (!Facilities.Offered(db, st.index)) continue;
                int item = Facilities.Product(db, st.index);
                made.Add(item);
                if (item == Facilities.CreditsItem) { credits++; continue; }
                var it = db.Item(item);
                if (it.categoryId >= 22 && it.categoryId <= 24) goods++;
                else if (it.TypeId == 1) consumables++;
                else gear++;
                Assert.LessOrEqual(it.techLevel, st.techLevel, st.name);
                Assert.Greater(it.occurrence, 0, st.name);
                Assert.That(it.blueprint == null || it.blueprint.Count == 0, st.name + ": nothing a blueprint makes");
                Assert.False(Session.IsBooze(item), st.name);
                Assert.AreNotEqual(109, item, "never Buskat, the Kaamo Club's price");
                Assert.That(item < 201 || item > 205, st.name + ": no plasma");
                float perHour = Facilities.UnitsPerHour(db, st.index, item, 1);
                Assert.LessOrEqual(perHour, Facilities.MaxUnitsPerHour + 0.01f, st.name + ": no more than a hold carries");
                Assert.GreaterOrEqual(perHour, 1f / Facilities.StorageHours - 0.001f, st.name + ": a piece every StorageHours at least");
            }
            Assert.Greater(made.Count, 15, "stations make different things");
            Assert.That(goods + consumables + gear + credits, Is.InRange(45, 55), "about 50 stations have room for one");
            Assert.That(goods > 0 && consumables > 0 && gear > 0, $"goods {goods}, consumables {consumables}, gear {gear}");
            Assert.That(credits, Is.InRange(1, (goods + consumables + gear + credits) / 6), "a few stations make credits");
        }

        [Test]
        public void GearIsSlowerAndCreditsAreWorthLessThanGoods()
        {
            var db = Db;
            int st = Station(db, 8).index;
            float goods = Facilities.UnitsPerHour(db, st, 155, 1) * Facilities.Value(db, 155);
            int gun = db.Items.Find(i => i.TypeId == 0 && i.occurrence > 0 && i.minPrice > 0).index;
            Assert.AreEqual(goods * Facilities.GearRate, Facilities.UnitsPerHour(db, st, gun, 1) * Facilities.Value(db, gun), 1f);
            Assert.AreEqual(goods * Facilities.CreditsRate, Facilities.UnitsPerHour(db, st, Facilities.CreditsItem, 1), 1f);
        }

        [Test]
        public void ACreditsFacilityPaysIntoTheAccountWithoutTheHold()
        {
            var db = Db;
            var st = db.Stations.Find(s => Facilities.Offered(db, s.index) && Facilities.Product(db, s.index) == Facilities.CreditsItem);
            Session.PlaySeconds = 0f;
            Afford(db, st.index);
            Assert.True(Facilities.Buy(db, st.index));
            var f = Facilities.At(st.index);
            Session.PlaySeconds = f.readyAt + 3600f;
            long before = Session.Credits;
            int load = Shop.CargoLoad();
            int n = Facilities.Collect(db, st.index);
            Assert.AreEqual((int)Facilities.UnitsPerHour(db, st.index, Facilities.CreditsItem, 1), n, 1);
            Assert.AreEqual(before + n, Session.Credits);
            Assert.AreEqual(load, Shop.CargoLoad());
        }

        [Test]
        public void EachTierPaysBackSlowerAndEachFacilityCostsMore()
        {
            var db = Db;
            int st = Station(db, 5).index;
            float rate = Facilities.BaseRate(db, st);
            Assert.AreEqual(Facilities.PaybackHours, Facilities.Price(db, st, 1) / rate, 0.01f);
            float last = 0f;
            for (int tier = 1; tier <= Facilities.MaxTier; tier++)
            {
                float extra = (Facilities.UnitsPerHour(db, st, 155, tier) - Facilities.UnitsPerHour(db, st, 155, tier - 1)) * Facilities.Value(db, 155);
                float payback = Facilities.Price(db, st, tier) / extra;
                Assert.Greater(payback, last, $"tier {tier}");
                last = payback;
            }
            long first = Facilities.Price(db, st, 1);
            Session.Facilities.Add(new Facility { station = -5, item = 155, tier = 1 });
            Assert.Greater(Facilities.Price(db, st, 1), first, "the next facility costs more");
        }

        [Test]
        public void ItMakesOverPlayTimeUpToTheCapAndOnlyCollectFillsTheHold()
        {
            var db = Db;
            int st = Station(db, 5).index;
            Session.PlaySeconds = 1000f;
            Afford(db, st);
            long credits = Session.Credits, price = Facilities.Price(db, st, 1);
            Assert.IsNull(Facilities.Refusal(db, st));
            Assert.True(Facilities.Buy(db, st));
            Assert.AreEqual(credits - price, Session.Credits);
            Assert.AreEqual(0, Shop.CargoLoad(), "the construction goods are used");
            var f = Facilities.At(st);
            Assert.True(Facilities.Building(f));
            Session.PlaySeconds = f.readyAt - 1f;
            Assert.AreEqual(0f, Facilities.Stored(db, f), "nothing while building");
            Session.PlaySeconds = f.readyAt + 3600f;
            float perHour = Facilities.UnitsPerHour(db, st, f.item, 1);
            Assert.AreEqual(perHour, Facilities.Stored(db, f), perHour * 0.01f + 0.01f);
            Assert.AreEqual(0, Shop.CargoLoad(), "never into the hold by itself");
            Session.PlaySeconds = f.readyAt + 3600f * 100f;
            int cap = Facilities.Capacity(db, st, f.item, 1);
            Assert.AreEqual(cap, Facilities.Stored(db, f), 0.01f, "stops at the cap");
            int room = Shop.FreeCargo(db);
            int n = Facilities.Collect(db, st);
            Assert.AreEqual(Mathf.Min(cap, room), n);
            Assert.AreEqual(n, Shop.CargoOf(f.item));
            Assert.AreEqual(cap - n, Facilities.Stored(db, f), 0.01f, "what didn't fit stays");
        }

        [Test]
        public void ARefusedPurchaseTakesNothing()
        {
            var db = Db;
            int st = Station(db, 3).index;
            Session.Credits = 10;
            Session.Cargo = new List<ItemStack>();
            Assert.IsNotNull(Facilities.Refusal(db, st));
            Assert.False(Facilities.Buy(db, st));
            Assert.AreEqual(10, Session.Credits);
            Assert.IsNull(Facilities.At(st));
        }

        [Test]
        public void UpgradesKeepWhatWasMadeAndStopAtTheTopTier()
        {
            var db = Db;
            int st = Station(db, 8).index;
            Session.PlaySeconds = 0f;
            Afford(db, st);
            Facilities.Buy(db, st);
            var f = Facilities.At(st);
            Session.PlaySeconds = f.readyAt + 3600f;
            float made = Facilities.Stored(db, f);
            Afford(db, st);
            Assert.True(Facilities.Buy(db, st));
            Assert.AreEqual(2, f.tier);
            Assert.AreEqual(made, Facilities.Stored(db, f), 0.01f, "kept, nothing more while upgrading");
            Session.PlaySeconds = f.readyAt;
            Afford(db, st);
            Assert.True(Facilities.Buy(db, st));
            Session.PlaySeconds = f.readyAt;
            Afford(db, st);
            Assert.IsNotNull(Facilities.Refusal(db, st), "tier 3 is the top");
        }

        [Test]
        public void MultiplayerOffersTheSameStations()
        {
            var db = Db;
            var single = db.Stations.FindAll(s => Facilities.Offered(db, s.index)).ConvertAll(s => s.index);
            var old = NetSession.ActiveProvider;
            try
            {
                NetSession.ActiveProvider = () => true;
                CollectionAssert.AreEqual(single, db.Stations.FindAll(s => Facilities.Offered(db, s.index)).ConvertAll(s => s.index),
                    "each player's own facilities, at the same stations");
            }
            finally { NetSession.ActiveProvider = old; }
        }

        [Test]
        public void TheFacilitiesSurviveTheSavesJson()
        {
            var data = new SaveData { facilities = new List<Facility> { new Facility { station = 7, item = 155, tier = 2, readyAt = 12f, since = 15f, stored = 3.5f } } };
            var back = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)).facilities[0];
            Assert.AreEqual((7, 155, 2, 12f, 15f, 3.5f), (back.station, back.item, back.tier, back.readyAt, back.since, back.stored));
        }
    }
}
