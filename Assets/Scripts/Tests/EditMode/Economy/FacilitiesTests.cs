// FacilitiesTests.cs
// Feature: remake-only station facilities (Facilities): slots like the crew's (each unlocked, a building licence), a
// facility at any station of tech level 1+ making one of up to three products of that station's own over playing time,
// up to a storage cap, kept there until collected; wear raises the chance it breaks down; repairs; demolishing.
// Expected: every such station offers up to three distinct stocked things of one kind, up to one tech level above (gear
// down to 3 below), never booze, Buskat or plasma, at most 80 units an hour, gear at least a piece every 4 h; slots must
// be unlocked (doubling prices, at most 6); building pays back in 10 h, each further tier slower; nothing is made while
// building or after a breakdown; output stops at the cap; nothing enters the hold until Collect, which takes only what
// fits; a repair costs in step with the wear (a breakdown more), resets the wear and rolls the same life for the same
// moment; higher tiers break less; demolishing frees the slot and pays a quarter back; the facilities survive the save's
// JSON and multiplayer offers the same stations.

using System.Collections.Generic;
using GoF2Remake.Data;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public class FacilitiesTests : EconomyTest
    {
        [SetUp]
        public void FacilitiesOn() => Session.GameRules |= SavedGameRules.Facilities;   // the game's rule (part of the remake extras)

        [Test]
        public void TheRuleOffIsTheOriginalGame()
        {
            var db = Db;
            int st = Station(db, 5).index;
            Session.GameRules -= SavedGameRules.Facilities;
            Assert.IsFalse(Facilities.Enabled);
            Assert.IsEmpty(db.Stations.FindAll(s => Facilities.Offered(db, s.index)), "no Facility button anywhere");
            Session.GameRules |= SavedGameRules.Facilities;
            Assert.IsTrue(Facilities.Offered(db, st));
        }

        /// <summary>A station of this tech level whose facility makes goods (tons in the hold).</summary>
        static StationData Station(Database db, int tech) => db.Stations.Find(s => s.techLevel == tech && Facilities.Offered(db, s.index)
            && db.Item(Facilities.Product(db, s.index)) is ItemData it && it.categoryId >= 22 && it.categoryId <= 24);

        /// <summary>Credits, every slot and the construction goods for the station's next tier.</summary>
        static void Afford(Database db, int station)
        {
            Session.Credits = 100000000;
            Session.FacilitySlots = Facilities.MaxSlots;
            Session.Cargo = new List<ItemStack>();
            foreach (var (item, tons) in Facilities.Materials(db, station, Facilities.NextTier(station))) Shop.AddToCargo(item, tons);
        }

        /// <summary>Builds there and keeps it from breaking down (for the tests of what it makes).</summary>
        static Facility BuildSound(Database db, int station)
        {
            Afford(db, station);
            Assert.IsTrue(Facilities.Buy(db, station), Facilities.Refusal(db, station));
            var f = Facilities.At(station);
            f.breaksAt = float.MaxValue;
            return f;
        }

        [Test]
        public void EveryStationOffersAFewThingsOfItsOwnKind()
        {
            var db = Db;
            var made = new HashSet<int>();
            int offered = 0, goods = 0, consumables = 0, gear = 0, credits = 0;
            foreach (var st in db.Stations)
            {
                bool eligible = st.techLevel >= 1 && !GoF2Remake.Modding.ModWorld.IsMobile(st.index);
                Assert.AreEqual(eligible, Facilities.Offered(db, st.index), st.name + ": any station of tech level 1 or more");
                if (!eligible) continue;
                offered++;
                var choices = Facilities.Choices(db, st.index);
                Assert.That(choices.Count, Is.InRange(1, Facilities.ChoiceCount), st.name);
                Assert.AreEqual(choices.Count, new HashSet<int>(choices).Count, st.name + ": distinct");
                // One kind a station (a goods station's goods may also be blueprint parts: the same group).
                static Facilities.Kind Group(Facilities.Kind k) => k == Facilities.Kind.Parts ? Facilities.Kind.Goods : k;
                var kind = Group(Facilities.KindOf(db, choices[0]));
                foreach (int item in choices)
                {
                    made.Add(item);
                    Assert.AreEqual(kind, Group(Facilities.KindOf(db, item)), st.name + ": one kind a station");
                    if (item == Facilities.CreditsItem) { credits++; continue; }
                    var it = db.Item(item);
                    if (it.categoryId >= 22 && it.categoryId <= 24) goods++;
                    else if (it.TypeId == 1) consumables++;
                    else gear++;
                    Assert.LessOrEqual(it.techLevel, st.techLevel + 1, st.name + ": up to one tech level above");
                    Assert.Greater(it.occurrence, 0, st.name);
                    Assert.That(it.blueprint == null || it.blueprint.Count == 0, st.name + ": nothing a blueprint makes");
                    Assert.False(Session.IsBooze(item), st.name);
                    Assert.AreNotEqual(109, item, "never Buskat, the Kaamo Club's price");
                    Assert.That(item < 201 || item > 205, st.name + ": no plasma");
                    float perHour = Facilities.UnitsPerHour(db, st.index, item, 1);
                    Assert.LessOrEqual(perHour, Facilities.MaxUnitsPerHour + 0.01f, st.name + ": no more than a hold carries");
                    Assert.GreaterOrEqual(perHour, 1f / Facilities.StorageHours - 0.001f, st.name + ": a piece every StorageHours at least");
                }
            }
            Assert.Greater(offered, 100);
            Assert.Greater(made.Count, 40, "stations make different things");
            Assert.That(goods > 0 && consumables > 0 && gear > 0 && credits > 0, $"goods {goods}, consumables {consumables}, gear {gear}, credits {credits}");
        }

        [Test]
        public void HigherTechLevelsMakeMoreButNotTenTimesMore()
        {
            var db = Db;
            int low = db.Stations.Find(s => s.techLevel == 1).index, high = db.Stations.Find(s => s.techLevel == 10).index;
            float ratio = Facilities.BaseRate(db, high) / (float)Facilities.BaseRate(db, low);
            Assert.That(ratio, Is.InRange(2f, 3.5f), "with slots at any station, tech level 1 stays worth building");
        }

        [Test]
        public void SlotsAreUnlockedOneByOneAtRisingPrices()
        {
            var db = Db;
            int st = Station(db, 5).index;
            Session.Credits = 100000000;
            Assert.AreEqual(0, Facilities.Slots, "none free");
            Assert.IsNotNull(Facilities.Refusal(db, st), "no slot: no building");
            long last = 0;
            for (int n = 1; n <= Facilities.MaxSlots; n++)
            {
                long price = Facilities.NextSlotPrice;
                Assert.Greater(price, last, $"slot {n} dearer than the one before");
                long before = Session.Credits;
                Assert.IsTrue(Facilities.BuySlot());
                Assert.AreEqual(before - price, Session.Credits);
                Assert.AreEqual(n, Facilities.Slots);
                last = price;
            }
            Assert.AreEqual(-1, Facilities.NextSlotPrice);
            Assert.IsFalse(Facilities.BuySlot(), "at most MaxSlots");
            Session.FacilitySlots = 1;
            Session.Credits = 100;
            Assert.IsFalse(Facilities.BuySlot(), "not without the credits");
            Assert.AreEqual(1, Facilities.Slots);
        }

        [Test]
        public void AFullSetOfSlotsStopsTheNextFacility()
        {
            var db = Db;
            var stations = db.Stations.FindAll(s => s.techLevel >= 3 && Facilities.Offered(db, s.index));
            Session.FacilitySlots = 2;
            for (int i = 0; i < 2; i++) { Afford(db, stations[i].index); Session.FacilitySlots = 2; Assert.IsTrue(Facilities.Buy(db, stations[i].index)); }
            Afford(db, stations[2].index);
            Session.FacilitySlots = 2;
            Assert.AreEqual(0, Facilities.FreeSlots);
            Assert.IsFalse(Facilities.Buy(db, stations[2].index), "every slot in use");
            StringAssert.Contains("slot", Facilities.Refusal(db, stations[2].index));
        }

        [Test]
        public void ThePlayerPicksOneOfTheStationsProducts()
        {
            var db = Db;
            var st = db.Stations.Find(s => Facilities.Offered(db, s.index) && Facilities.Choices(db, s.index).Count == Facilities.ChoiceCount);
            var choices = Facilities.Choices(db, st.index);
            Afford(db, st.index);
            Assert.IsTrue(Facilities.Buy(db, st.index, choices[2]));
            Assert.AreEqual(choices[2], Facilities.At(st.index).item);
            Assert.AreEqual(new List<int> { choices[2] }, Facilities.Choices(db, st.index), "built: its product alone");
            var other = db.Stations.Find(s => s.index != st.index && Facilities.Offered(db, s.index) && Facilities.Choices(db, s.index).Count >= 2);
            int first = Facilities.Choices(db, other.index)[0];
            Afford(db, other.index);
            Assert.IsTrue(Facilities.Buy(db, other.index, 999999));
            Assert.AreEqual(first, Facilities.At(other.index).item, "something not offered: its first");
        }

        [Test]
        public void EachTierPaysBackSlower()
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
            f.breaksAt = float.MaxValue;
            Assert.AreEqual(price, f.invested);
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
        public void ABreakdownStopsItUntilFixedAndCostsMoreThanUpkeep()
        {
            var db = Db;
            int st = Station(db, 6).index;
            Session.PlaySeconds = 0f;
            var f = BuildSound(db, st);
            float perHour = Facilities.UnitsPerHour(db, st, f.item, 1);
            f.breaksAt = f.readyAt + 3600f;   // it breaks after an hour
            Session.PlaySeconds = f.readyAt + 3 * 3600f;
            Assert.IsTrue(Facilities.Broken(f));
            Assert.AreEqual(perHour, Facilities.Stored(db, f), perHour * 0.01f + 0.01f, "nothing after the breakdown");
            Assert.AreEqual(0f, Facilities.PerHourNow(db, f));
            double worth = perHour * Facilities.Value(db, f.item);
            Assert.AreEqual(worth * Facilities.BreakdownHours, Facilities.RepairCost(db, f), worth * 0.01 + 1);
            Assert.IsTrue(Facilities.Repair(db, st));
            Assert.IsFalse(Facilities.Broken(f), "fixed");
            Assert.AreEqual(0f, Facilities.Wear(f), 0.001f, "as new");
            Assert.Greater(f.breaksAt, Session.PlaySeconds, "a new life");
            float stored = Facilities.Stored(db, f);
            Session.PlaySeconds += 600f;
            Assert.Greater(Facilities.Stored(db, f), stored, "working again");
        }

        [Test]
        public void UpkeepFollowsTheWearAndTheSameRepairRollsTheSameLife()
        {
            var db = Db;
            int st = Station(db, 6).index;
            Session.PlaySeconds = 0f;
            var f = BuildSound(db, st);
            Session.PlaySeconds = f.readyAt + 4 * 3600f;
            float wear = Facilities.Wear(f);
            Assert.That(wear, Is.InRange(0.15f, 0.25f), "4 h of a tier 1 facility");
            double worth = Facilities.UnitsPerHour(db, st, f.item, 1) * Facilities.Value(db, f.item);
            Assert.AreEqual(worth * Facilities.MaintenanceHours * wear, Facilities.RepairCost(db, f), worth * 0.01 + 1);
            Assert.Less(Facilities.RepairCost(db, f), worth * Facilities.BreakdownHours, "fixing it up in time is cheaper");
            var copy = JsonUtility.FromJson<Facility>(JsonUtility.ToJson(f));
            Assert.IsTrue(Facilities.Repair(db, st));
            float life = f.breaksAt;
            Session.Facilities.Clear();
            Session.Facilities.Add(copy);
            Assert.IsTrue(Facilities.Repair(db, st));
            Assert.AreEqual(life, copy.breaksAt, "a reloaded save repaired at the same moment gets the same life");
        }

        [Test]
        public void HigherTiersBreakLess()
        {
            var db = Db;
            int st = Station(db, 6).index;
            Session.PlaySeconds = 0f;
            var f = BuildSound(db, st);
            Session.PlaySeconds = f.readyAt;
            float last = 1f;
            for (int tier = 1; tier <= Facilities.MaxTier; tier++)
            {
                f.tier = tier;
                float chance = Facilities.BreakChance(f, 12f);
                Assert.Less(chance, last, $"tier {tier}: the chance in the first 12 h");
                last = chance;
            }
            f.tier = 1;
            Assert.That(Facilities.BreakChance(f, 4f), Is.InRange(0.03f, 0.15f), "tier 1, 4 h after a repair: now and then");
            Assert.That(Facilities.BreakChance(f, 24f), Is.GreaterThan(0.8f), "left for a day: almost surely");
        }

        [Test]
        public void ARefusedPurchaseTakesNothing()
        {
            var db = Db;
            int st = Station(db, 3).index;
            Session.FacilitySlots = 1;
            Session.Credits = 10;
            Session.Cargo = new List<ItemStack>();
            var goods = Facilities.Materials(db, st, 1);
            Assert.IsNotEmpty(goods);
            foreach (var (item, tons) in goods) Shop.AddToCargo(item, tons);
            var before = Session.Cargo.ConvertAll(s => (s.item, s.amount));
            Assert.IsNotNull(Facilities.Refusal(db, st));
            Assert.False(Facilities.Buy(db, st));
            foreach (var (item, amount) in before) Assert.AreEqual(amount, Shop.CargoOf(item));
            Assert.AreEqual(10, Session.Credits);
            Assert.IsNull(Facilities.At(st));
        }

        [Test]
        public void UpgradesKeepWhatWasMadeAndStopAtTheTopTier()
        {
            var db = Db;
            int st = Station(db, 8).index;
            Session.PlaySeconds = 0f;
            var f = BuildSound(db, st);
            Session.PlaySeconds = f.readyAt + 3600f;
            float made = Facilities.Stored(db, f);
            Afford(db, st);
            Assert.True(Facilities.Buy(db, st));
            Assert.AreEqual(2, f.tier);
            Assert.AreEqual(made, Facilities.Stored(db, f), 0.01f, "kept, nothing more while upgrading");
            Assert.AreEqual(0f, Facilities.Wear(f), 0.001f, "an upgrade leaves it as new");
            Session.PlaySeconds = f.readyAt;
            Afford(db, st);
            Assert.True(Facilities.Buy(db, st));
            Session.PlaySeconds = f.readyAt;
            Afford(db, st);
            Assert.IsNotNull(Facilities.Refusal(db, st), "tier 3 is the top");
        }

        [Test]
        public void DemolishingFreesTheSlotAndPaysAQuarterBack()
        {
            var db = Db;
            int st = Station(db, 4).index;
            var f = BuildSound(db, st);
            long invested = f.invested;
            Session.FacilitySlots = 1;
            Assert.AreEqual(0, Facilities.FreeSlots);
            long before = Session.Credits;
            Assert.AreEqual(invested / 4, Facilities.Demolish(st));
            Assert.AreEqual(before + invested / 4, Session.Credits);
            Assert.IsNull(Facilities.At(st));
            Assert.AreEqual(1, Facilities.FreeSlots, "the slot is free again");
        }

        [Test]
        public void ACreditsFacilityPaysIntoTheAccountWithoutTheHold()
        {
            var db = Db;
            var st = db.Stations.Find(s => Facilities.Offered(db, s.index) && Facilities.Product(db, s.index) == Facilities.CreditsItem);
            Session.PlaySeconds = 0f;
            var f = BuildSound(db, st.index);
            Session.PlaySeconds = f.readyAt + 3600f;
            long before = Session.Credits;
            int load = Shop.CargoLoad();
            int n = Facilities.Collect(db, st.index);
            Assert.AreEqual((int)Facilities.UnitsPerHour(db, st.index, Facilities.CreditsItem, 1), n, 1);
            Assert.AreEqual(before + n, Session.Credits);
            Assert.AreEqual(load, Shop.CargoLoad());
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
            var data = new SaveData
            {
                facilitySlots = 3,
                facilities = new List<Facility> { new Facility { station = 7, item = 155, tier = 2, readyAt = 12f, since = 15f, stored = 3.5f, invested = 900, wornSince = 20f, breaksAt = 99f } },
            };
            var back = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
            var f = back.facilities[0];
            Assert.AreEqual(3, back.facilitySlots);
            Assert.AreEqual((7, 155, 2, 12f, 15f, 3.5f, 900L, 20f, 99f), (f.station, f.item, f.tier, f.readyAt, f.since, f.stored, f.invested, f.wornSince, f.breaksAt));
        }
    }
}
