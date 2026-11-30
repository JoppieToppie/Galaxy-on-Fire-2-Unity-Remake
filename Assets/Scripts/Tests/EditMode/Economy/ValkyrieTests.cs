// ValkyrieTests.cs
// Feature: remake-only Valkyrie rebuild (Valkyrie, part of the Station facilities rule): once the Supernova campaign is
// finished the player rebuilds the battlestation at Herjaza in three stages at Kothar's yard, then it is a home like the
// Kaamo Club.
// Expected: only in a finished GoF2 campaign with the rule on; goods delivered over several trips, the stage paid and
// timed; orbit 101 dockable again once done; then it has a storage of its own (the club's stays apart; hulls kept
// elsewhere go to the home last docked at) and sells its own VIP Card (a facility discount there); two home facilities need no slot, offer the best of
// every kind and wear slower; remote repairs cost CrewCost times as much; the state survives the save's JSON.

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.World;
using NUnit.Framework;

namespace GoF2Remake.Tests
{
    public class ValkyrieTests : EconomyTest
    {
        [SetUp]
        public void AfterTheCampaigns()
        {
            Session.GameRules |= SavedGameRules.Facilities;
            Session.FreePlay = false;
            Session.CampaignMission = Story.LastIndex;
            Session.StationIndex = 78;
            Session.PlaySeconds = 0f;
        }

        /// <summary>Every stage delivered, paid and finished.</summary>
        static void Rebuild()
        {
            for (int s = 0; s < Valkyrie.Stages; s++)
            {
                Session.Credits = 100000000;
                Session.Cargo = new List<ItemStack>();
                foreach (var (item, need, _) in Valkyrie.Goods(s)) Shop.AddToCargo(item, need);
                Valkyrie.Deliver();
                Assert.IsTrue(Valkyrie.StartStage(), Valkyrie.Refusal());
                Session.PlaySeconds = Session.ValkyrieReadyAt + 1f;
            }
        }

        [Test]
        public void OnlyAfterTheSupernovaCampaignWithTheRule()
        {
            Assert.IsTrue(Valkyrie.Available);
            Session.CampaignMission = Story.LastIndex - 1;
            Assert.IsFalse(Valkyrie.Available, "the Supernova campaign isn't over");
            Session.CampaignMission = Story.LastIndex;
            Session.FreePlay = true;
            Assert.IsFalse(Valkyrie.Available, "free play keeps it standing");
            Session.FreePlay = false;
            Session.GameRules &= ~SavedGameRules.Facilities;
            Assert.IsFalse(Valkyrie.Available, "the original game");
        }

        [Test]
        public void StagesTakeGoodsOverTripsThenCreditsAndTime()
        {
            Session.Credits = 100000000;
            var goods = Valkyrie.Goods(0);
            Session.Cargo = new List<ItemStack>();
            Shop.AddToCargo(goods[0].item, 10);
            Assert.AreEqual(10, Valkyrie.Deliver());
            Assert.AreEqual(0, Shop.CargoOf(goods[0].item));
            Assert.IsNotNull(Valkyrie.Refusal(), "goods still missing");
            Assert.IsFalse(Valkyrie.StartStage());
            foreach (var (item, need, _) in goods) Shop.AddToCargo(item, need + 5);
            Valkyrie.Deliver();
            Assert.AreEqual(15, Shop.CargoOf(goods[0].item), "only what the stage still needs is taken");
            long before = Session.Credits;
            Assert.IsTrue(Valkyrie.StartStage(), Valkyrie.Refusal());
            Assert.AreEqual(before - Valkyrie.Cost(0), Session.Credits);
            Assert.IsTrue(Valkyrie.Building);
            Assert.AreEqual(-1, Valkyrie.Open, "nothing to deliver while the yard works");
            Session.PlaySeconds = Session.ValkyrieReadyAt + 1f;
            Assert.AreEqual(1, Valkyrie.Open);
            Assert.IsFalse(Valkyrie.Rebuilt);
        }

        [Test]
        public void RebuiltItStandsWithItsOwnStorage()
        {
            Assert.IsTrue(OrbitLayout.IsEmptyOrbit(Valkyrie.Station, Session.WorldIndex));
            Assert.IsFalse(KaamoClub.StorageAt(Valkyrie.Station));
            Rebuild();
            Assert.IsTrue(Valkyrie.Rebuilt);
            Assert.IsFalse(OrbitLayout.IsEmptyOrbit(Valkyrie.Station, Session.WorldIndex), "dockable again");
            Assert.IsTrue(KaamoClub.HasStorage);
            Assert.IsTrue(KaamoClub.StorageAt(Valkyrie.Station));
            Assert.IsFalse(KaamoClub.StorageAt(KaamoClub.Station), "the club is not the player's");
            Assert.IsTrue(Valkyrie.VipForSale, "its own VIP Card on sale there");
            Assert.IsFalse(KaamoClub.VipForSale, "not the club's");
            Assert.IsTrue(KaamoClub.Store(12, 0, new List<int>()), "a hull kept elsewhere goes to the only home");
            Assert.AreEqual(1, Session.ValkyrieShips.Count);
            Assert.AreEqual(0, Session.KaamoShips.Count);
            // The club bought too: its storage stays its own, and hulls go to the home docked at, else the one last docked at.
            Session.KaamoState = 3;
            Session.StationIndex = KaamoClub.Station;
            Assert.IsFalse(KaamoClub.HasShip(12), "the Valkyrie's hull isn't in the club");
            KaamoClub.AddToStorage(new[] { new ItemStack(155, 4) });
            Assert.AreEqual(4, Session.KaamoItems.Find(x => x.item == 155).amount);
            Assert.IsFalse(Session.ValkyrieItems.Exists(x => x.item == 155));
            Session.LastHome = Valkyrie.Station;
            Session.StationIndex = 78;
            Assert.IsTrue(KaamoClub.HomeIsValkyrie);
            Assert.IsTrue(KaamoClub.HasShip(12));
        }

        [Test]
        public void TwoHomeFacilitiesWithTheBestChoices()
        {
            Rebuild();
            var db = Db;
            var choices = Facilities.Choices(db, Valkyrie.Station);
            Assert.Contains(Facilities.CreditsItem, choices);
            Assert.GreaterOrEqual(choices.Count, 4, "every kind");
            foreach (int item in choices)
            {
                if (item == Facilities.CreditsItem) continue;
                var kind = Facilities.KindOf(db, item);
                foreach (int other in Facilities.Products(db, kind, 10))
                    if (!choices.Contains(other)) Assert.LessOrEqual(Facilities.Value(db, other), Facilities.Value(db, item), $"the best {kind}");
            }
            Assert.Greater(Facilities.BaseRate(db, Valkyrie.Station), Facilities.BaseRate(db, db.Stations.Find(st => st.techLevel == 8).index),
                "the top output rate");
            Session.FacilitySlots = 0;
            for (int bay = 0; bay < Valkyrie.HomeBays; bay++)
            {
                Session.Credits = 100000000;
                Session.Cargo = new List<ItemStack>();
                foreach (var (item, tons) in Facilities.Materials(db, Valkyrie.Station, 1)) Shop.AddToCargo(item, tons);
                Assert.AreEqual(bay, Facilities.FreeBay(Valkyrie.Station));
                Assert.IsNull(Facilities.Refusal(db, Valkyrie.Station, bay), "no slot licence needed");
                Assert.IsTrue(Facilities.Buy(db, Valkyrie.Station, choices[bay], bay));
            }
            Assert.AreEqual(-1, Facilities.FreeBay(Valkyrie.Station), "two spots");
            Assert.AreEqual(0, Facilities.SlotsUsed);
            Assert.AreNotEqual(Facilities.At(Valkyrie.Station, 0).item, Facilities.At(Valkyrie.Station, 1).item);
            var f = Facilities.At(Valkyrie.Station, 1);
            Assert.AreEqual(Facilities.LifeHoursOf(1) * Valkyrie.HomeLife, Facilities.LifeOf(f), 1e-3f);
            Assert.AreNotEqual(Facilities.At(Valkyrie.Station, 0).breaksAt, f.breaksAt, "each spot its own life");
            Session.PlaySeconds = f.readyAt + 3600f;
            Assert.AreEqual(Facilities.RepairCost(db, f) * Valkyrie.CrewCost, Facilities.RepairCost(db, f, true), 2f);
            Facilities.Demolish(Valkyrie.Station, 1);
            Assert.IsNotNull(Facilities.At(Valkyrie.Station, 0), "only that spot");
            Assert.AreEqual(1, Facilities.FreeBay(Valkyrie.Station));
        }

        [Test]
        public void ItsVipCardDiscountsItsFacilitiesOnly()
        {
            var db = Db;
            Assert.IsFalse(Valkyrie.VipForSale, "nothing to sell before it stands");
            Rebuild();
            int other = db.Stations.Find(st => st.techLevel == 5 && Facilities.Offered(db, st.index)).index;
            long home = Facilities.Price(db, Valkyrie.Station, 1), away = Facilities.Price(db, other, 1);
            Session.Credits = Valkyrie.VipPrice - 1;
            Assert.IsFalse(Valkyrie.BuyVip(), "short of credits");
            Session.Credits = Valkyrie.VipPrice;
            Assert.IsTrue(Valkyrie.BuyVip());
            Assert.AreEqual(0, Session.Credits);
            Assert.IsFalse(Valkyrie.VipForSale, "bought once");
            Assert.AreEqual(home - home * Valkyrie.VipDiscountPercent / 100, Facilities.Price(db, Valkyrie.Station, 1));
            Assert.AreEqual(away, Facilities.Price(db, other, 1), "only at the Valkyrie");
            Assert.IsFalse(KaamoClub.VipDiscount, "nothing to do with the club's card");
            Session.Credits = 100000000;
            Session.Cargo = new List<ItemStack>();
            foreach (var (item, tons) in Facilities.Materials(db, Valkyrie.Station, 1)) Shop.AddToCargo(item, tons);
            Assert.IsTrue(Facilities.Buy(db, Valkyrie.Station, Facilities.Choices(db, Valkyrie.Station)[0]));
            var f = Facilities.At(Valkyrie.Station);
            Session.PlaySeconds = f.readyAt + 3600f;
            Session.ValkyrieVip = false;
            long full = Facilities.RepairCost(db, f);
            Session.ValkyrieVip = true;
            Assert.AreEqual(full - full * Valkyrie.VipDiscountPercent / 100, Facilities.RepairCost(db, f), "repairs too");
        }

        [Test]
        public void RemoteRepairsNeedTheValkyrie()
        {
            var db = Db;
            int st = db.Stations.Find(s => s.techLevel == 5 && Facilities.Offered(db, s.index)).index;
            Session.FacilitySlots = 1;
            Session.Credits = 100000000;
            Session.Cargo = new List<ItemStack>();
            foreach (var (item, tons) in Facilities.Materials(db, st, 1)) Shop.AddToCargo(item, tons);
            Assert.IsTrue(Facilities.Buy(db, st));
            Session.PlaySeconds = Facilities.At(st).readyAt + 3600f;
            Assert.IsFalse(Facilities.Repair(db, st, true), "no crews yet");
            float now = Session.PlaySeconds;
            Rebuild();
            Session.PlaySeconds = System.Math.Max(now, Session.PlaySeconds);
            Assert.IsTrue(Facilities.Repair(db, st, true));
        }

        [Test]
        public void TheRebuildSurvivesTheSave()
        {
            Session.ValkyrieStage = 2;
            Session.ValkyrieReadyAt = 1234f;
            Session.ValkyrieDelivered = new[] { 3, 4, 5 };
            Session.ValkyrieShips = new List<StoredShip> { new StoredShip(12, 0, new List<int>(), null) };
            Session.ValkyrieItems = new List<ItemStack> { new ItemStack(155, 9) };
            Session.LastHome = Valkyrie.Station;
            Session.ValkyrieVip = true;
            Assert.IsTrue(SaveGame.TryParse(SaveGame.SnapshotJson(), Database.Load(), out var back, out string problem), problem);
            Assert.AreEqual(2, back.valkyrieStage);
            Assert.AreEqual(1234f, back.valkyrieReadyAt);
            CollectionAssert.AreEqual(new[] { 3, 4, 5 }, back.valkyrieDelivered);
            Assert.AreEqual(12, back.valkyrieShips[0].ship);
            Assert.AreEqual(9, back.valkyrieItems[0].amount);
            Assert.AreEqual(Valkyrie.Station, back.lastHome);
            Assert.IsTrue(back.valkyrieVip);
            back.valkyrieStage = 9;
            Assert.IsFalse(SaveGame.TryParse(UnityEngine.JsonUtility.ToJson(back), Database.Load(), out _, out problem), "a stage past the last");
        }

        [Test]
        public void CornySpeaksVoidInTheRebuiltValkyriesLounge()
        {
            var agents = new List<Agent>();
            Valkyrie.SeatCorny(Valkyrie.Station, agents);
            Assert.IsEmpty(agents, "not rebuilt yet");
            Rebuild();
            for (int i = 0; i < 5; i++) agents.Add(new Agent { offer = AgentOffer.SmallTalk });
            Valkyrie.SeatCorny(Valkyrie.Station, agents);
            Valkyrie.SeatCorny(Valkyrie.Station, agents);   // a kept bar on the next docking
            Assert.AreEqual(5, agents.Count, "in a small talker's place in a full bar");
            Assert.AreEqual(1, agents.FindAll(a => a.corny).Count, "once");
            var kothar = new List<Agent>();
            Valkyrie.SeatCorny(Valkyrie.Yard, kothar);
            Assert.IsEmpty(kothar, "only at the Valkyrie");

            var chat = new LoungeChat(Db, agents.Find(a => a.corny), Valkyrie.Station, null);
            chat.Start();
            Assert.IsTrue(chat.Alien && chat.SingleOkay);
            StringAssert.IsMatch("^[A-Z]{3,6}( [A-Z]{3,6}){1,3}[.!]$", chat.Text);
            Assert.IsNull(chat.VoiceName(), "no Terran greeting");
        }
    }
}
